using KRAFT.Results.Contracts.Nominations;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.GetWaitingRequests;

internal static class GetWaitingNominationRequestsEndpoint
{
    internal const string Name = "GetWaitingNominationRequests";

    internal static IEndpointRouteBuilder MapGetWaitingNominationRequestsEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/nomination-requests/waiting-on-kraft", static async (
            [FromServices] GetWaitingNominationRequestsHandler handler,
            CancellationToken cancellationToken) =>
            TypedResults.Ok(await handler.Handle(cancellationToken)))
        .WithName(Name)
        .WithTags("Nominations")
        .WithSummary("Gets the requests to be registered that wait on KRAFT.")
        .WithDescription("A request waits on KRAFT when the lifter's club on the meet date has no active admin. Earliest answer deadline first, then oldest first; lapsed requests are left out.")
        .Produces<IReadOnlyList<WaitingNominationRequest>>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
