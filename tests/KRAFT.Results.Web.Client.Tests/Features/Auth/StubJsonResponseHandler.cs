using System.Net;
using System.Net.Http.Json;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

internal sealed class StubJsonResponseHandler<T>(T body) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(body),
        });
}
