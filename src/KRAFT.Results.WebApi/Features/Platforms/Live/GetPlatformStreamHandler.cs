using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;

using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets.GetMeetStream;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// Sends the platform's whole state on connecting and after every committed change of its meet, with no merge window
// (docs/adr/0008-live-updates-over-server-sent-events.md, revisions). The caller is authorized when the stream opens.
internal sealed class GetPlatformStreamHandler(
    LivePlatforms platforms,
    IServiceScopeFactory scopeFactory,
    PlatformChangeSignal signal,
    TimeProvider timeProvider)
{
    internal const string StateEvent = "state";
    internal const string HeartbeatEvent = "heartbeat";

    // Often enough for a screen to notice within half a minute that its stream has died.
    internal static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(10);

    public async Task<Result<IAsyncEnumerable<SseItem<string>>>> Handle(string slug, int number, CancellationToken cancellationToken)
    {
        Result<LivePlatformKey> key = await platforms.FindAsync(slug, number, cancellationToken);

        if (key.IsFailure)
        {
            return key.Error;
        }

        LivePlatformKey found = key.FromResult();
        return new Result<IAsyncEnumerable<SseItem<string>>>(StreamAsync(found, signal.Subscribe(found.Meet.MeetId), cancellationToken));
    }

    private async IAsyncEnumerable<SseItem<string>> StreamAsync(
        LivePlatformKey key,
        MeetChangeSubscription subscription,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using MeetChangeSubscription _ = subscription;

        DateOnly sentOn = Today();

        yield return new SseItem<string>(await ReadAsync(key, cancellationToken), StateEvent);

        while (true)
        {
            bool? changed = await NextAsync(subscription.Reader, cancellationToken);

            if (changed is null)
            {
                yield break;
            }

            // A meet that has ended runs no more; the screen's next connection is refused.
            DateOnly today = Today();

            if (!key.Meet.Days.IsOngoingOn(today))
            {
                yield break;
            }

            // A state leaves out the wait for a session of another day, so a new day needs a new state.
            if (changed.Value || today != sentOn)
            {
                sentOn = today;
                yield return new SseItem<string>(await ReadAsync(key, cancellationToken), StateEvent);
            }
            else
            {
                yield return new SseItem<string>(string.Empty, HeartbeatEvent);
            }
        }
    }

    private DateOnly Today() => DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

    private async Task<string> ReadAsync(LivePlatformKey key, CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        LivePlatforms reader = scope.ServiceProvider.GetRequiredService<LivePlatforms>();
        LivePlatform live = await reader.LoadAsync(key, track: false, cancellationToken);
        SessionStart? start = await reader.AwaitedStartAsync(live, cancellationToken);
        PlatformState state = live.ToState(timeProvider.GetUtcNow().UtcDateTime, start);
        return JsonSerializer.Serialize(state, JsonSerializerOptions.Web);
    }

    // True on a change, false when the heartbeat is due, null when the screen leaves.
    private async Task<bool?> NextAsync(ChannelReader<bool> signals, CancellationToken streamEnds)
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
