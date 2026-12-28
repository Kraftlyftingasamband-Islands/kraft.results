using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;

using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Tests.Features.Users.WaitingRequests;

namespace KRAFT.Results.Web.Client.Tests.Features.Displays;

// Answers "/displays/{Key}/stream" with an event stream the test pushes states into, and 404 for any other key or
// when Gone is set.
internal sealed class DisplayApi : HttpMessageHandler
{
    internal const string Key = "display-key-for-tests";

    private readonly ConcurrentQueue<PushStream> _streams = new();

    internal bool Gone { get; set; }

    internal int StreamRequests => _streams.Count;

    internal PushStream Latest => _streams.Last();

    internal void Push(DisplayState state) =>
        Latest.Push($"event: state\ndata: {JsonSerializer.Serialize(state, JsonSerializerOptions.Web)}\n\n");

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (Gone || request.RequestUri!.AbsolutePath != $"/displays/{Key}/stream")
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        PushStream stream = new();
        _streams.Enqueue(stream);
        StreamContent content = new(stream);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/event-stream");
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }

    protected override void Dispose(bool disposing)
    {
        foreach (PushStream stream in _streams)
        {
            stream.End();
        }

        base.Dispose(disposing);
    }
}
