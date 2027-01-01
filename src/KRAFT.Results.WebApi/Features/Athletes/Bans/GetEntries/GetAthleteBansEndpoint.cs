using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Bans.GetEntries;

internal static class GetAthleteBansEndpoint
{
    internal const string Name = "GetAthleteBans";

    internal static RouteGroupBuilder MapGetAthleteBansEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{slug}/bans", static async (
            [FromRoute] string slug,
            [FromServices] GetAthleteBansHandler handler,
            CancellationToken cancellationToken) =>
            await handler.Handle(slug, cancellationToken) is { } bans
                ? TypedResults.Ok(bans)
                : BanErrorResults.ToHttpResult(AthleteErrors.AthleteNotFound))
        .WithName(Name)
        .WithSummary("Gets an athlete's competition bans.")
        .WithDescription("Gets every ban of an athlete, newest first.")
        .Produces<IReadOnlyList<AthleteBan>>()
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
