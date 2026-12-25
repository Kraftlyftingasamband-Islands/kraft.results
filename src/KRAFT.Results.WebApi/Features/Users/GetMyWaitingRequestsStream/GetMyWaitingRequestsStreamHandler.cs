using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Threading.Channels;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users.GetMyWaitingRequests;

using Microsoft.IdentityModel.JsonWebTokens;

namespace KRAFT.Results.WebApi.Features.Users.GetMyWaitingRequestsStream;

// Every recount runs GetMyWaitingRequests in its own scope, so club admin rights are read from the database each
// time (docs/adr/0007-club-admin-rights-from-database.md) and no DbContext lives as long as the stream.
internal sealed class GetMyWaitingRequestsStreamHandler(
    IServiceScopeFactory scopeFactory,
    WaitingRequestsSignal signal,
    TimeProvider timeProvider)
{
    internal static readonly TimeSpan MergeWindow = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan RecountInterval = TimeSpan.FromMinutes(5);

    public async Task<Result<IAsyncEnumerable<WaitingRequestCounts>>> Handle(ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        // Subscribed before the first count, so a change committed while it runs is not missed.
        WaitingRequestsSubscription subscription = signal.Subscribe();
        Result<WaitingRequestCounts> first;

        try
        {
            first = await CountAsync(cancellationToken);
        }
        catch
        {
            subscription.Dispose();
            throw;
        }

        if (first.IsFailure)
        {
            subscription.Dispose();
            return first.Error;
        }

        return new Result<IAsyncEnumerable<WaitingRequestCounts>>(
            StreamAsync(subscription, first.FromResult(), ExpiresAt(caller), cancellationToken));
    }

    private static DateTimeOffset? ExpiresAt(ClaimsPrincipal caller) =>
        long.TryParse(caller.FindFirstValue(JwtRegisteredClaimNames.Exp), NumberStyles.Integer, CultureInfo.InvariantCulture, out long seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

    private static TimeSpan Clamp(TimeSpan untilExpiry) => untilExpiry < TimeSpan.Zero ? TimeSpan.Zero : untilExpiry;

    private async IAsyncEnumerable<WaitingRequestCounts> StreamAsync(
        WaitingRequestsSubscription subscription,
        WaitingRequestCounts first,
        DateTimeOffset? expiresAt,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using WaitingRequestsSubscription _ = subscription;
        using CancellationTokenSource untilExpiry = expiresAt is null
            ? new CancellationTokenSource()
            : new CancellationTokenSource(Clamp(expiresAt.Value - timeProvider.GetUtcNow()), timeProvider);
        using CancellationTokenSource streamEnds = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, untilExpiry.Token);

        WaitingRequestCounts sent = first;
        yield return first;

        while (true)
        {
            Result<WaitingRequestCounts>? next = await NextCountAsync(subscription.Reader, streamEnds.Token);

            // Ended by the caller, by token expiry, or because the caller no longer exists.
            if (next is null || next.IsFailure)
            {
                yield break;
            }

            WaitingRequestCounts counts = next.FromResult();

            if (counts != sent)
            {
                sent = counts;
                yield return counts;
            }
        }
    }

    // Waits for a signal or the periodic recount, whichever comes first, then counts. Null when the stream ends.
    private async Task<Result<WaitingRequestCounts>?> NextCountAsync(ChannelReader<bool> signals, CancellationToken streamEnds)
    {
        try
        {
            using CancellationTokenSource recountDue = new(RecountInterval, timeProvider);
            using CancellationTokenSource waitEnds = CancellationTokenSource.CreateLinkedTokenSource(streamEnds, recountDue.Token);

            try
            {
                await signals.WaitToReadAsync(waitEnds.Token);

                // Signals arriving close together, such as saves during results entry, share one recount.
                await Task.Delay(MergeWindow, timeProvider, streamEnds);
                signals.TryRead(out bool _);
            }
            catch (OperationCanceledException) when (!streamEnds.IsCancellationRequested)
            {
                // The periodic recount is due: it catches changes nothing signals, such as a request lapsing.
            }

            return await CountAsync(streamEnds);
        }
        catch (OperationCanceledException) when (streamEnds.IsCancellationRequested)
        {
            return null;
        }
    }

    private async Task<Result<WaitingRequestCounts>> CountAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        GetMyWaitingRequestsHandler handler = scope.ServiceProvider.GetRequiredService<GetMyWaitingRequestsHandler>();
        return await handler.Handle(cancellationToken);
    }
}
