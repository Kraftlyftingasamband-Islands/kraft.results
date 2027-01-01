using System.Net.ServerSentEvents;
using System.Text.Json;
using System.Threading.Channels;

namespace KRAFT.Results.Web.Client.Features.Meets;

/// <summary>
/// Keeps the pages of ongoing meets live. One stream per meet is held open to the API however many pages show it,
/// and each change is read once, in the view of a signed-out visitor, for every page of the meet; the page of an admin
/// or a meet operator then reads for itself (docs/adr/0008-live-updates-over-server-sent-events.md). The stream says
/// only that the meet changed, so who sees which results stays decided by the meet endpoints.
/// </summary>
public sealed class LiveMeetFeed : IDisposable
{
    internal static readonly TimeSpan MergeWindow = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan RefetchInterval = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan FirstReconnectDelay = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan LongestReconnectDelay = TimeSpan.FromSeconds(60);

    private const double ReconnectJitter = 0.2;

    private readonly HttpClient _visitorClient;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Meet> _meets = new(StringComparer.Ordinal);

    // The client must carry no user's token: what it reads is shown to every viewer who is neither an admin nor a
    // meet operator.
    public LiveMeetFeed(HttpClient visitorClient, TimeProvider timeProvider)
    {
        _visitorClient = visitorClient;
        _timeProvider = timeProvider;
    }

    public void Dispose()
    {
        Meet[] meets;

        lock (_lock)
        {
            meets = [.. _meets.Values];
            _meets.Clear();
        }

        foreach (Meet meet in meets)
        {
            meet.Stop();
        }

        _visitorClient.Dispose();
    }

    // Calls back after every read of the meet with what a visitor sees, or null when the read failed. The stream
    // closes when the last page of the meet stops watching.
    internal IDisposable Watch(string slug, Func<MeetPageData?, Task> onRead)
    {
        Watcher watcher = new(onRead);
        Meet? started = null;

        lock (_lock)
        {
            if (!_meets.TryGetValue(slug, out Meet? meet))
            {
                meet = new Meet(slug);
                _meets[slug] = meet;
                started = meet;
            }

            meet.Watchers.Add(watcher);
        }

        if (started is not null)
        {
            _ = StreamAsync(started);
            _ = ReadLoopAsync(started);
        }

        return new WatchHandle(() => StopWatching(slug, watcher));
    }

    // Spreads reconnects after a deploy so the meets do not all reconnect at once.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Jitter for a reconnect delay, not a secret.")]
    private static TimeSpan WithJitter(TimeSpan delay) =>
        delay * (1 + (((Random.Shared.NextDouble() * 2) - 1) * ReconnectJitter));

    private void StopWatching(string slug, Watcher watcher)
    {
        Meet? stopped = null;

        lock (_lock)
        {
            if (!_meets.TryGetValue(slug, out Meet? meet) || !meet.Watchers.Remove(watcher))
            {
                return;
            }

            if (meet.Watchers.Count == 0)
            {
                _meets.Remove(slug);
                stopped = meet;
            }
        }

        stopped?.Stop();
    }

    // Reconnects after a drop with a doubling delay, until the last page stops watching.
    private async Task StreamAsync(Meet meet)
    {
        CancellationToken cancellationToken = meet.Stopping;
        TimeSpan delay = FirstReconnectDelay;

        try
        {
            while (true)
            {
                await ReadStreamAsync(meet, () => delay = FirstReconnectDelay, cancellationToken);
                await Task.Delay(WithJitter(delay), _timeProvider, cancellationToken);
                delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, LongestReconnectDelay.Ticks));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The last page of the meet stopped watching.
        }
    }

    private async Task ReadStreamAsync(Meet meet, Action onEvent, CancellationToken cancellationToken)
    {
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, new Uri($"/meets/{Uri.EscapeDataString(meet.Slug)}/stream", UriKind.Relative));

            // Read as it arrives: HttpClient.Timeout then covers only the wait for the headers.
            using HttpResponseMessage response = await _visitorClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            // Not found while the meet is not ongoing; the periodic read tells the pages when it has ended.
            if (!response.IsSuccessStatusCode)
            {
                return;
            }

            await using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken);

            // Every event, the first on connecting included, asks for a read: changes made while the stream was
            // down are read then.
            await foreach (SseItem<string> _ in SseParser.Create(body).EnumerateAsync(cancellationToken))
            {
                onEvent();
                meet.ReadRequests.Writer.TryWrite(true);
            }
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // A deploy, a network drop or a timeout while waiting for the headers: try again.
        }
    }

    // Reads after a change, merging changes within the merge window into one read, and at least every refetch
    // interval, which also covers changes the API does not signal.
    private async Task ReadLoopAsync(Meet meet)
    {
        CancellationToken cancellationToken = meet.Stopping;
        ChannelReader<bool> requests = meet.ReadRequests.Reader;

        try
        {
            while (true)
            {
                using (CancellationTokenSource readDue = new(RefetchInterval, _timeProvider))
                using (CancellationTokenSource waitEnds = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, readDue.Token))
                {
                    try
                    {
                        await requests.WaitToReadAsync(waitEnds.Token);
                        await Task.Delay(MergeWindow, _timeProvider, cancellationToken);
                        requests.TryRead(out bool _);
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        // The periodic read is due.
                    }
                }

                MeetPageData? data = await ReadAsync(meet.Slug, cancellationToken);
                await NotifyAsync(meet, data);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The last page of the meet stopped watching.
        }
    }

    private async Task<MeetPageData?> ReadAsync(string slug, CancellationToken cancellationToken)
    {
        try
        {
            return await MeetPageLoader.LoadAsync(_visitorClient, slug, isAdmin: false);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    private async Task NotifyAsync(Meet meet, MeetPageData? data)
    {
        Watcher[] watchers;

        lock (_lock)
        {
            watchers = [.. meet.Watchers];
        }

        foreach (Watcher watcher in watchers)
        {
            try
            {
                await watcher.OnRead(data);
            }
#pragma warning disable CA1031 // One page failing to apply an update must not stop the others getting it
            catch (Exception)
            {
                // The page keeps what it showed and gets the next update.
            }
#pragma warning restore CA1031
        }
    }

    private sealed class Watcher(Func<MeetPageData?, Task> onRead)
    {
        internal Func<MeetPageData?, Task> OnRead { get; } = onRead;
    }

    private sealed class WatchHandle(Action stop) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                stop();
            }
        }
    }

    // The source is cancelled but never disposed: the stream and read loops still hold its token when it is
    // cancelled, and a cancelled source holds no timer or wait handle.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "See above.")]
    private sealed class Meet(string slug)
    {
#pragma warning disable S2930 // See the type's comment.
        private readonly CancellationTokenSource _stopping = new();
#pragma warning restore S2930

        internal string Slug { get; } = slug;

        internal List<Watcher> Watchers { get; } = [];

        // One pending request is enough: a read takes in every change before it.
        internal Channel<bool> ReadRequests { get; } = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
        });

        internal CancellationToken Stopping => _stopping.Token;

        internal void Stop() => _stopping.Cancel();
    }
}
