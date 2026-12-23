using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Remove;

internal static class RemoveClubHistoryEntryEndpoint
{
    internal const string Name = "RemoveClubHistoryEntry";

    internal static RouteGroupBuilder MapRemoveClubHistoryEntryEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapDelete("/{slug}/clubhistory/{clubHistoryEntryId:int}", static async (
            [FromRoute] string slug,
            [FromRoute] int clubHistoryEntryId,
            [FromServices] RemoveClubHistoryEntryHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, clubHistoryEntryId, cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.NoContent(),
                failure: ClubHistoryErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Removes a club history entry.")
        .WithDescription("Removes an entry from an athlete's club history, joining neighbours of the same club into the older one.")
        .Produces(StatusCodes.Status204NoContent)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
