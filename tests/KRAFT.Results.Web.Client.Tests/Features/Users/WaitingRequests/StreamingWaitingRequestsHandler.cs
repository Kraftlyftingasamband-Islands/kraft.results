using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts.Users;

namespace KRAFT.Results.Web.Client.Tests.Features.Users.WaitingRequests;

// Answers "/users/me" and "/users/me/waiting-requests", and opens an event stream the test pushes numbers into
// for each request to "/users/me/waiting-requests/stream".
internal sealed class StreamingWaitingRequestsHandler(CurrentUser me) : HttpMessageHandler
{
    internal const string StreamPath = "/users/me/waiting-requests/stream";

    private readonly ConcurrentQueue<OpenStream> _streams = new();

    internal WaitingRequestCounts? Counts { get; set; }

    internal HttpStatusCode StreamStatus { get; set; } = HttpStatusCode.OK;

    // While set, "/users/me/waiting-requests" answers only once the task completes.
    internal Task? HoldCounts { get; set; }

    internal int StreamsAsked { get; private set; }

    internal IReadOnlyList<OpenStream> Streams => [.. _streams];

    internal OpenStream Latest => Streams[^1];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri!.AbsolutePath;

        if (path == "/users/me")
        {
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(me) };
        }

        if (path == "/users/me/waiting-requests")
        {
            WaitingRequestCounts? counts = Counts;

            if (HoldCounts is not null)
            {
                await HoldCounts;
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(counts) };
        }

        if (path == StreamPath)
        {
            StreamsAsked++;

            if (StreamStatus != HttpStatusCode.OK)
            {
                return new HttpResponseMessage(StreamStatus);
            }

            OpenStream stream = new();
            _streams.Enqueue(stream);
            StreamContent content = new(stream.Body);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/event-stream");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    internal sealed class OpenStream
    {
        internal PushStream Body { get; } = new();

        internal void Send(WaitingRequestCounts counts) =>
            Body.Push($"data: {JsonSerializer.Serialize(counts, JsonSerializerOptions.Web)}\n\n");
    }
}
