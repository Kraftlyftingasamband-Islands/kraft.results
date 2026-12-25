using System.Security.Claims;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Users.GetMyWaitingRequestsStream;

internal static class GetMyWaitingRequestsStreamEndpoint
{
    internal const string Name = "GetMyWaitingRequestsStream";

    internal static RouteGroupBuilder MapGetMyWaitingRequestsStreamEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/me/waiting-requests/stream", static async (
            ClaimsPrincipal caller,
            [FromServices] GetMyWaitingRequestsStreamHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<IAsyncEnumerable<WaitingRequestCounts>> result = await handler.Handle(caller, cancellationToken);

            return result.Match<IResult>(
                success: counts => TypedResults.ServerSentEvents(counts),
                failure: _ => TypedResults.Unauthorized());
        })
        .WithName(Name)
        .WithSummary("Streams the caller's waiting-request numbers as server-sent events.")
        .WithDescription("Sends the numbers of GetMyWaitingRequests at once, then again each time they change. The stream ends when the caller's token expires.")
        .Produces<WaitingRequestCounts>(contentType: "text/event-stream")
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .RequireAuthorization();

        return endpoints;
    }
}
