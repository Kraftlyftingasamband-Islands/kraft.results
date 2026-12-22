using KRAFT.Results.Contracts.Clubs;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Clubs.GetRecords;

internal static class GetClubRecordsEndpoint
{
    internal const string Name = "GetClubRecords";

    internal static RouteGroupBuilder MapGetClubRecordsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{slug}/records", async Task<IResult> (
            [FromRoute] string slug,
            [FromServices] GetClubRecordsHandler handler,
            CancellationToken cancellationToken) =>
            await handler.Handle(slug, cancellationToken) is not { } result
                ? TypedResults.NotFound()
                : TypedResults.Ok(result))
        .WithName(Name)
        .WithSummary("Gets a team's current records")
        .WithDescription("Gets the current-era Icelandic records set by lifters competing for the team, grouped by holder")
        .Produces<ClubRecords>()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
