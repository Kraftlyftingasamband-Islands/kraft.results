using KRAFT.Results.Contracts.Clubs;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Clubs.GetSeason;

internal static class GetClubSeasonEndpoint
{
    internal const string Name = "GetClubSeason";

    internal static RouteGroupBuilder MapGetClubSeasonEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{slug}/seasons/{year:int}", async Task<IResult> (
            [FromRoute] string slug,
            [FromRoute] int year,
            [FromServices] GetClubSeasonHandler handler,
            CancellationToken cancellationToken) =>
            await handler.Handle(slug, year, cancellationToken) is not { } result
                ? TypedResults.NotFound()
                : TypedResults.Ok(result))
        .WithName(Name)
        .WithSummary("Gets a team's season")
        .WithDescription("Gets a team's top lifters and meet results for one calendar year")
        .Produces<ClubSeason>()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
