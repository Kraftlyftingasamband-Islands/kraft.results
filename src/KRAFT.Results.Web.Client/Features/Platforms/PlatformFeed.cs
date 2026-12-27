using System.Net.ServerSentEvents;
using System.Text.Json;

using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

namespace KRAFT.Results.Web.Client.Features.Platforms;

/// <summary>
/// Follows one platform's stream for one operator screen, with the signed-in user's client: the stream is authorized
/// when it opens. Each state replaces the last. A drop, or no event for longer than the server's heartbeat allows, is
/// reported as lost and retried with a growing delay until the screen closes.
/// </summary>
internal sealed class PlatformFeed : IAsyncDisposable
{
    internal static readonly TimeSpan SilenceLimit = TimeSpan.FromSeconds(25);
    internal static readonly TimeSpan FirstReconnectDelay = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan LongestReconnectDelay = TimeSpan.FromSeconds(10);

    private const double ReconnectJitter = 0.2;

    private readonly HttpClient _client;
    private readonly string _path;
    private readonly TimeProvider _timeProvider;
    private readonly Func<PlatformFeedEvent, Task> _onEvent;
    private readonly CancellationTokenSource _stopping = new();
    private Task? _running;

    internal PlatformFeed(HttpClient client, string slug, int number, TimeProvider timeProvider, Func<PlatformFeedEvent, Task> onEvent)
    {
        _client = client;
        _path = $"/meets/{Uri.EscapeDataString(slug)}/platforms/{number}/stream";
        _timeProvider = timeProvider;
        _onEvent = onEvent;
    }

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();

        if (_running is not null)
        {
            try
            {
                await _running;
            }
            catch (OperationCanceledException)
            {
                // Stopped.
            }
        }

        _stopping.Dispose();
    }

    internal void Start() => _running = RunAsync(_stopping.Token);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Jitter for a reconnect delay, not a secret.")]
    private static TimeSpan WithJitter(TimeSpan delay) =>
        delay * (1 + (((Random.Shared.NextDouble() * 2) - 1) * ReconnectJitter));

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        TimeSpan delay = FirstReconnectDelay;

        while (!cancellationToken.IsCancellationRequested)
        {
            bool received = await ReadAsync(cancellationToken);

            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (received)
            {
                delay = FirstReconnectDelay;
            }

            await _onEvent(PlatformFeedEvent.Lost());
            await Task.Delay(WithJitter(delay), _timeProvider, cancellationToken);
            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, LongestReconnectDelay.Ticks));
        }
    }

    // True when at least one state arrived before the stream ended.
    private async Task<bool> ReadAsync(CancellationToken cancellationToken)
    {
        bool received = false;
        using CancellationTokenSource silence = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        silence.CancelAfter(SilenceLimit);

        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, new Uri(_path, UriKind.Relative));
            using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, silence.Token);

            if (!response.IsSuccessStatusCode)
            {
                await _onEvent(PlatformFeedEvent.Refused(response.StatusCode, await EntryText.ReadErrorCodeAsync(response)));
                return false;
            }

            await using Stream body = await response.Content.ReadAsStreamAsync(silence.Token);

            await foreach (SseItem<string> item in SseParser.Create(body).EnumerateAsync(silence.Token))
            {
                silence.CancelAfter(SilenceLimit);

                if (item.EventType == "state" && JsonSerializer.Deserialize<PlatformState>(item.Data, JsonSerializerOptions.Web) is PlatformState state)
                {
                    received = true;
                    await _onEvent(PlatformFeedEvent.Received(state));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // A deploy, a network drop, a silent stream or a timeout while waiting for the headers: try again.
        }

        return received;
    }
}
