using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;

using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets.GetMeetStream;
using KRAFT.Results.WebApi.Features.Platforms.Live;

namespace KRAFT.Results.WebApi.Features.Platforms.Displays;

// Sends a platform's display state on connecting and after every committed change of its meet, with no merge window,
// as the operator stream does. The key is checked again on every change and heartbeat, so a replaced key, or a meet
// whose last day has passed, ends the stream and the screen's next connection is refused.
internal sealed class GetDisplayStreamHandler(
    PlatformDisplays displays,
    IServiceScopeFactory scopeFactory,
    PlatformChangeSignal signal,
    TimeProvider timeProvider)
{
    public async Task<Result<IAsyncEnumerable<SseItem<string>>>> Handle(string key, CancellationToken cancellationToken)
    {
        Result<LivePlatformKey> found = await displays.FindAsync(key, cancellationToken);

        if (found.IsFailure)
        {
            return found.Error;
        }

        LivePlatformKey platform = found.FromResult();
        return new Result<IAsyncEnumerable<SseItem<string>>>(StreamAsync(key, signal.Subscribe(platform.Meet.MeetId), cancellationToken));
    }

    private async IAsyncEnumerable<SseItem<string>> StreamAsync(
        string key,
        MeetChangeSubscription subscription,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using MeetChangeSubscription _ = subscription;
        bool changed = true;
        DateOnly? sentOn = null;

        while (true)
        {
            await using (AsyncServiceScope scope = scopeFactory.CreateAsyncScope())
            {
                PlatformDisplays reader = scope.ServiceProvider.GetRequiredService<PlatformDisplays>();
                Result<LivePlatformKey> found = await reader.FindAsync(key, cancellationToken);

                if (found.IsFailure)
                {
                    yield break;
                }

                DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

                // A state leaves out the wait for a session of another day, so a new day needs a new state.
                if (changed || today != sentOn)
                {
                    sentOn = today;
                    DisplayState state = await reader.ReadAsync(found.FromResult(), cancellationToken);
                    yield return new SseItem<string>(JsonSerializer.Serialize(state, JsonSerializerOptions.Web), GetPlatformStreamHandler.StateEvent);
                }
                else
                {
                    yield return new SseItem<string>(string.Empty, GetPlatformStreamHandler.HeartbeatEvent);
                }
            }

            bool? next = await NextAsync(subscription.Reader, cancellationToken);

            if (next is null)
            {
                yield break;
            }

            changed = next.Value;
        }
    }

    // True on a change, false when the heartbeat is due, null when the screen leaves.
    private async Task<bool?> NextAsync(ChannelReader<bool> signals, CancellationToken streamEnds)
    {
        try
        {
            using CancellationTokenSource heartbeatDue = new(GetPlatformStreamHandler.HeartbeatInterval, timeProvider);
            using CancellationTokenSource waitEnds = CancellationTokenSource.CreateLinkedTokenSource(streamEnds, heartbeatDue.Token);

            try
            {
                await signals.WaitToReadAsync(waitEnds.Token);
            }
            catch (OperationCanceledException) when (!streamEnds.IsCancellationRequested)
            {
                return false;
            }

            signals.TryRead(out bool _);
            return true;
        }
        catch (OperationCanceledException) when (streamEnds.IsCancellationRequested)
        {
            return null;
        }
    }
}
