using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

internal sealed class StubErrorResponseHandler(HttpStatusCode statusCode, string code) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(statusCode)
        {
            Content = JsonContent.Create(new ErrorResponse(code, "description")),
        });
}
