using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Add;

internal static class AddClubHistoryEntryEndpoint
{
    internal const string Name = "AddClubHistoryEntry";

    internal static RouteGroupBuilder MapAddClubHistoryEntryEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{slug}/clubhistory", static async (
            [FromRoute] string slug,
            [FromBody] AddClubHistoryEntryCommand command,
            [FromServices] AddClubHistoryEntryHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<int> result = await handler.Handle(slug, command, cancellationToken);

            return result.Match<IResult>(
                success: id => TypedResults.Created($"/athletes/{slug}/clubhistory/{id}", new { ClubHistoryEntryId = id }),
                failure: ClubHistoryErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Records a club switch.")
        .WithDescription("Adds an entry to an athlete's club history. A second switch in one calendar year needs the board exemption.")
        .Produces(StatusCodes.Status201Created)
        .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
