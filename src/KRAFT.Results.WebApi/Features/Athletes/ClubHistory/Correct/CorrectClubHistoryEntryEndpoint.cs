using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Correct;

internal static class CorrectClubHistoryEntryEndpoint
{
    internal const string Name = "CorrectClubHistoryEntry";

    internal static RouteGroupBuilder MapCorrectClubHistoryEntryEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/{slug}/clubhistory/{clubHistoryEntryId:int}", static async (
            [FromRoute] string slug,
            [FromRoute] int clubHistoryEntryId,
            [FromBody] CorrectClubHistoryEntryCommand command,
            [FromServices] CorrectClubHistoryEntryHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, clubHistoryEntryId, command, cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.Ok(),
                failure: ClubHistoryErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Corrects a club history entry.")
        .WithDescription("Sets the club and start date of an entry in an athlete's club history and clears its estimated mark. A club admin may correct only the start date of a lifter whose history is one entry in their club.")
        .Produces(StatusCodes.Status200OK)
        .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireAuthenticatedUser());

        return endpoints;
    }
}
