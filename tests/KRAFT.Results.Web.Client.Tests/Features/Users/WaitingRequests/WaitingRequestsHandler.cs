using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Users;

namespace KRAFT.Results.Web.Client.Tests.Features.Users.WaitingRequests;

// Answers "/users/me" and "/users/me/waiting-requests"; Counts may change between requests to stand for an answered request.
internal sealed class WaitingRequestsHandler(CurrentUser me) : HttpMessageHandler
{
    private readonly ConcurrentQueue<string> _paths = new();

    internal WaitingRequestCounts? Counts { get; set; }

    internal bool Fails { get; init; }

    internal int WaitingRequestsAsked => _paths.Count(p => p == "/users/me/waiting-requests");

    internal IReadOnlyCollection<string> Paths => _paths;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri!.AbsolutePath;
        _paths.Enqueue(path);

        if (path == "/users/me")
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(me) });
        }

        if (path == "/users/me/waiting-requests" && !Fails)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Counts) });
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
    }
}
