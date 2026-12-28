using System.Net;
using System.Net.ServerSentEvents;
using System.Text.Json;
using System.Threading.Channels;

using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Displays;

/// <summary>
/// Keeps the venue's displays live (DOMAIN.md § Displays). One stream per display key is held open to the API however
/// many screens show it, and each state is passed to all of them at once, with no merge window. A drop, or no event
/// for longer than the server's heartbeat allows, is reported as lost and retried with a growing delay; a key the API
/// no longer knows is reported as gone and not retried. The key is never logged.
/// </summary>
public sealed class DisplayFeed : IDisposable
{
    internal static readonly TimeSpan SilenceLimit = TimeSpan.FromSeconds(25);
    internal static readonly TimeSpan FirstReconnectDelay = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan LongestReconnectDelay = TimeSpan.FromSeconds(10);

    private const double ReconnectJitter = 0.2;

    private readonly HttpClient _client;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Display> _displays = new(StringComparer.Ordinal);

    // The client carries no user's token: the key is the only access a display has.
    public DisplayFeed(HttpClient client, TimeProvider timeProvider)
    {
        _client = client;
        _timeProvider = timeProvider;
    }

    private enum StreamEnd
    {
        Lost,
        AfterState,
        Gone,
    }

    public void Dispose()
    {
        Display[] displays;

        lock (_lock)
        {
            displays = [.. _displays.Values];
            _displays.Clear();
        }

        foreach (Display display in displays)
        {
            display.Stop();
        }

        _client.Dispose();
    }

    // Calls back with every event of the key's stream, starting with the last one when the stream is already open. The
    // stream closes when the last screen of the key stops watching.
    internal IDisposable Watch(string key, Func<DisplayFeedEvent, Task> onEvent)
    {
        Watcher watcher = new(onEvent);
        Display? started = null;

        lock (_lock)
        {
            if (!_displays.TryGetValue(key, out Display? display))
            {
                display = new Display(key);
                _displays[key] = display;
                started = display;
            }

            display.Watchers.Add(watcher);

            // Under the lock, so the last event comes before any later one.
            if (display.Last is DisplayFeedEvent last)
            {
                watcher.Post(last);
            }
        }

        if (started is not null)
        {
            _ = StreamAsync(started);
        }

        return new WatchHandle(() => StopWatching(key, watcher));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Jitter for a reconnect delay, not a secret.")]
    private static TimeSpan WithJitter(TimeSpan delay) =>
        delay * (1 + (((Random.Shared.NextDouble() * 2) - 1) * ReconnectJitter));

    private void StopWatching(string key, Watcher watcher)
    {
        Display? stopped = null;

        lock (_lock)
        {
            if (!_displays.TryGetValue(key, out Display? display) || !display.Watchers.Remove(watcher))
            {
                return;
            }

            watcher.Stop();

            if (display.Watchers.Count == 0)
            {
                _displays.Remove(key);
                stopped = display;
            }
        }

        stopped?.Stop();
    }

    private async Task StreamAsync(Display display)
    {
        CancellationToken cancellationToken = display.Stopping;
        TimeSpan delay = FirstReconnectDelay;

        try
        {
            while (true)
            {
                StreamEnd end = await ReadAsync(display, cancellationToken);

                if (end == StreamEnd.Gone)
                {
                    Notify(display, DisplayFeedEvent.Gone());
                    return;
                }

                if (end == StreamEnd.AfterState)
                {
                    delay = FirstReconnectDelay;
                }

                Notify(display, DisplayFeedEvent.Lost());
                await Task.Delay(WithJitter(delay), _timeProvider, cancellationToken);
                delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, LongestReconnectDelay.Ticks));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The last screen of the key stopped watching.
        }
    }

    private async Task<StreamEnd> ReadAsync(Display display, CancellationToken cancellationToken)
    {
        StreamEnd end = StreamEnd.Lost;
        using CancellationTokenSource silence = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        silence.CancelAfter(SilenceLimit);

        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, new Uri($"/displays/{Uri.EscapeDataString(display.Key)}/stream", UriKind.Relative));
            using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, silence.Token);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return StreamEnd.Gone;
            }

            if (!response.IsSuccessStatusCode)
            {
                return StreamEnd.Lost;
            }

            await using Stream body = await response.Content.ReadAsStreamAsync(silence.Token);

            await foreach (SseItem<string> item in SseParser.Create(body).EnumerateAsync(silence.Token))
            {
                silence.CancelAfter(SilenceLimit);

                if (item.EventType == "state" && JsonSerializer.Deserialize<DisplayState>(item.Data, JsonSerializerOptions.Web) is DisplayState state)
                {
                    end = StreamEnd.AfterState;
                    Notify(display, DisplayFeedEvent.Received(state));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // A deploy, a network drop, a silent stream or a timeout while waiting for the headers: try again.
        }

        return end;
    }

    private void Notify(Display display, DisplayFeedEvent feedEvent)
    {
        Watcher[] watchers;

        lock (_lock)
        {
            display.Last = feedEvent;
            watchers = [.. display.Watchers];
        }

        foreach (Watcher watcher in watchers)
        {
            watcher.Post(feedEvent);
        }
    }

    // Each screen gets its events in order through its own queue, so a screen slow to apply one, such as one whose
    // circuit is gone but not yet disposed, holds up neither the others nor the stream.
    private sealed class Watcher
    {
        private readonly Func<DisplayFeedEvent, Task> _onEvent;
        private readonly Channel<DisplayFeedEvent> _events = Channel.CreateUnbounded<DisplayFeedEvent>(new UnboundedChannelOptions { SingleReader = true });

        internal Watcher(Func<DisplayFeedEvent, Task> onEvent)
        {
            _onEvent = onEvent;
            _ = PumpAsync();
        }

        internal void Post(DisplayFeedEvent feedEvent) => _events.Writer.TryWrite(feedEvent);

        internal void Stop() => _events.Writer.TryComplete();

        private async Task PumpAsync()
        {
            await foreach (DisplayFeedEvent feedEvent in _events.Reader.ReadAllAsync())
            {
                try
                {
                    await _onEvent(feedEvent);
                }
#pragma warning disable CA1031 // One screen failing to apply an update must not stop it getting the next
                catch (Exception)
                {
                    // The screen keeps what it showed and gets the next update.
                }
#pragma warning restore CA1031
            }
        }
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

    // The source is cancelled but never disposed: the stream loop still holds its token when it is cancelled, and a
    // cancelled source holds no timer or wait handle.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "See above.")]
    private sealed class Display(string key)
    {
#pragma warning disable S2930 // See the type's comment.
        private readonly CancellationTokenSource _stopping = new();
#pragma warning restore S2930

        internal string Key { get; } = key;

        internal List<Watcher> Watchers { get; } = [];

        internal DisplayFeedEvent? Last { get; set; }

        internal CancellationToken Stopping => _stopping.Token;

        internal void Stop() => _stopping.Cancel();
    }
}
