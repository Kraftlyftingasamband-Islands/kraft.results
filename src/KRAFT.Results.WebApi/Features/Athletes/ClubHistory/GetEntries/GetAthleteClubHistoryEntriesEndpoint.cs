using KRAFT.Results.Contracts.Athletes;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory.GetEntries;

internal static class GetAthleteClubHistoryEntriesEndpoint
{
    internal const string Name = "GetAthleteClubHistoryEntries";

    internal static RouteGroupBuilder MapGetAthleteClubHistoryEntriesEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{slug}/clubhistory/entries", async Task<IResult> (
            [FromRoute] string slug,
            [FromServices] GetAthleteClubHistoryEntriesHandler handler,
            CancellationToken cancellationToken) =>
            await handler.Handle(slug, cancellationToken) is not { } result
                ? TypedResults.NotFound()
                : TypedResults.Ok(result))
        .WithName(Name)
        .WithSummary("Gets athlete club history entries")
        .WithDescription("Gets every entry in an athlete's club history, future ones included, newest first, with exact dates and marks")
        .Produces<IReadOnlyList<AthleteClubHistoryEntryDetails>>()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
