using System.Net.ServerSentEvents;
using System.Text.Json;

using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

// A display's open stream, read one state at a time.
internal sealed class DisplayStream : IAsyncDisposable
{
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(30));
    private readonly HttpRequestMessage _request;
    private HttpResponseMessage? _response;
    private Stream? _body;
    private IAsyncEnumerator<SseItem<string>>? _events;

    private DisplayStream(string key)
    {
        _request = new HttpRequestMessage(HttpMethod.Get, $"/displays/{key}/stream");
    }

    public async ValueTask DisposeAsync()
    {
        if (_events is not null)
        {
            await _events.DisposeAsync();
        }

        if (_body is not null)
        {
            await _body.DisposeAsync();
        }

        _response?.Dispose();
        _request.Dispose();
        _timeout.Dispose();
    }

    internal static async Task<DisplayStream> OpenAsync(HttpClient client, string key)
    {
        DisplayStream stream = new(key);

        try
        {
            stream._response = await client.SendAsync(stream._request, HttpCompletionOption.ResponseHeadersRead, stream._timeout.Token);
            stream._response.EnsureSuccessStatusCode();
            stream._body = await stream._response.Content.ReadAsStreamAsync(stream._timeout.Token);
            stream._events = SseParser.Create(stream._body).EnumerateAsync(stream._timeout.Token).GetAsyncEnumerator(stream._timeout.Token);
            return stream;
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    // Null when the stream ended.
    internal async Task<DisplayState?> NextAsync()
    {
        while (await _events!.MoveNextAsync())
        {
            if (_events.Current.EventType == "state")
            {
                return JsonSerializer.Deserialize<DisplayState>(_events.Current.Data, JsonSerializerOptions.Web)!;
            }
        }

        return null;
    }
}
