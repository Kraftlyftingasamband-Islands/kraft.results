using System.Net;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

internal sealed class StubResponseHandler(HttpStatusCode statusCode) : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(new HttpResponseMessage(statusCode));
    }
}
