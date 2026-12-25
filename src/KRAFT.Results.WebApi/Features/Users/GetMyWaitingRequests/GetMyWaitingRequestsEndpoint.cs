using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Users.GetMyWaitingRequests;

internal static class GetMyWaitingRequestsEndpoint
{
    internal const string Name = "GetMyWaitingRequests";

    internal static RouteGroupBuilder MapGetMyWaitingRequestsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/me/waiting-requests", static async (
            [FromServices] GetMyWaitingRequestsHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<WaitingRequestCounts> result = await handler.Handle(cancellationToken);

            return result.Match<IResult>(
                success: counts => TypedResults.Ok(counts),
                failure: _ => TypedResults.Unauthorized());
        })
        .WithName(Name)
        .WithSummary("Counts the claims and registration requests that wait on the caller's club and on KRAFT.")
        .WithDescription("Club is null unless the caller administers a club; Kraft is null unless the caller is a global admin. Lapsed requests are not counted. Revision changes whenever the set of claims and requests the caller can answer changes. Answers are the caller's unseen answers as an athlete, newest first, for every caller.")
        .Produces<WaitingRequestCounts>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .RequireAuthorization();

        return endpoints;
    }
}
