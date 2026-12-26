using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

using KRAFT.Results.WebApi.Abstractions;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.GetMeetStream;

internal sealed class GetMeetStreamHandler(
    IServiceScopeFactory scopeFactory,
    MeetChangeSignal signal,
    TimeProvider timeProvider)
{
    internal static readonly TimeSpan MergeWindow = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMinutes(5);

    public async Task<Result<IAsyncEnumerable<SseItem<string>>>> Handle(string slug, CancellationToken cancellationToken)
    {
        LiveMeet? meet = await FindAsync(slug, cancellationToken);

        if (meet is null)
        {
            return MeetErrors.MeetNotFound;
        }

        if (!meet.Days.IsOngoingOn(Today()))
        {
            return MeetErrors.MeetNotOngoing;
        }

        return new Result<IAsyncEnumerable<SseItem<string>>>(StreamAsync(meet, signal.Subscribe(meet.MeetId), cancellationToken));
    }

    private DateOnly Today() => DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

    private async Task<LiveMeet?> FindAsync(string slug, CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

        var row = await dbContext.Set<Meet>()
            .Where(m => m.Slug == slug)
            .Select(m => new { m.MeetId, m.Slug, m.StartDate, m.EndDate })
            .FirstOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new LiveMeet(row.MeetId, row.Slug, new MeetDays(DateOnly.FromDateTime(row.StartDate), DateOnly.FromDateTime(row.EndDate)));
    }

    private async IAsyncEnumerable<SseItem<string>> StreamAsync(
        LiveMeet meet,
        MeetChangeSubscription subscription,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using MeetChangeSubscription _ = subscription;

        yield return new SseItem<string>(meet.Slug, MeetStreamEvent.Connected);

        while (true)
        {
            string? eventType = await NextEventAsync(subscription.Reader, cancellationToken);

            if (eventType is null)
            {
                yield break;
            }

            yield return new SseItem<string>(meet.Slug, eventType);

            // A meet that has ended changes no more live; the viewer's next fetch shows it is no longer ongoing.
            if (!meet.Days.IsOngoingOn(Today()))
            {
                yield break;
            }
        }
    }

    // Waits for a signal or the heartbeat, whichever comes first. Null when the viewer leaves.
    private async Task<string?> NextEventAsync(ChannelReader<bool> signals, CancellationToken streamEnds)
    {
        try
        {
            using CancellationTokenSource heartbeatDue = new(HeartbeatInterval, timeProvider);
            using CancellationTokenSource waitEnds = CancellationTokenSource.CreateLinkedTokenSource(streamEnds, heartbeatDue.Token);

            try
            {
                await signals.WaitToReadAsync(waitEnds.Token);
            }
            catch (OperationCanceledException) when (!streamEnds.IsCancellationRequested)
            {
                return MeetStreamEvent.Heartbeat;
            }

            // Saves close together, such as attempts typed during a meet, share one event.
            await Task.Delay(MergeWindow, timeProvider, streamEnds);
            signals.TryRead(out bool _);
            return MeetStreamEvent.Changed;
        }
        catch (OperationCanceledException) when (streamEnds.IsCancellationRequested)
        {
            return null;
        }
    }

    private sealed record class LiveMeet(int MeetId, string Slug, MeetDays Days);
}
