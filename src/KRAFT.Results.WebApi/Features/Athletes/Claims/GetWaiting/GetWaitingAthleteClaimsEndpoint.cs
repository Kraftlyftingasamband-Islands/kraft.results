using KRAFT.Results.Contracts.Claims;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.GetWaiting;

internal static class GetWaitingAthleteClaimsEndpoint
{
    internal const string Name = "GetWaitingAthleteClaims";

    internal static RouteGroupBuilder MapGetWaitingAthleteClaimsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/waiting", static async (
            [FromServices] GetWaitingAthleteClaimsHandler handler,
            CancellationToken cancellationToken) =>
            TypedResults.Ok(await handler.Handle(cancellationToken)))
        .WithName(Name)
        .WithSummary("Gets the waiting athlete claims, oldest first.")
        .Produces<IReadOnlyList<WaitingAthleteClaim>>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
