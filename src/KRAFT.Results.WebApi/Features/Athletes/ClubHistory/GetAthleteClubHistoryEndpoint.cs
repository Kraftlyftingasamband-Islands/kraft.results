using KRAFT.Results.Contracts.Athletes;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

internal static class GetAthleteClubHistoryEndpoint
{
    internal const string Name = "GetAthleteClubHistory";

    internal static RouteGroupBuilder MapGetAthleteClubHistoryEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{slug}/clubhistory", async Task<IResult> (
            [FromRoute] string slug,
            [FromServices] GetAthleteClubHistoryHandler handler,
            CancellationToken cancellationToken) =>
            await handler.Handle(slug, cancellationToken) is not { } result
                ? TypedResults.NotFound()
                : TypedResults.Ok(result))
        .WithName(Name)
        .WithSummary("Gets athlete club history")
        .WithDescription("Gets the clubs a single athlete has belonged to, newest first, by its slug")
        .Produces<IReadOnlyList<AthleteClubHistoryEntry>>()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
