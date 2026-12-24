using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Claims;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.GetAnswered;

internal static class GetAnsweredAthleteClaimsEndpoint
{
    internal const string Name = "GetAnsweredAthleteClaims";

    internal static RouteGroupBuilder MapGetAnsweredAthleteClaimsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/answered", static async (
            [FromQuery] int? page,
            [FromServices] GetAnsweredAthleteClaimsHandler handler,
            CancellationToken cancellationToken) =>
            TypedResults.Ok(await handler.Handle(page ?? 1, cancellationToken)))
        .WithName(Name)
        .WithSummary("Gets approved, rejected and undone athlete claims, newest answer first, 20 at a time.")
        .Produces<PagedResponse<AnsweredAthleteClaim>>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
