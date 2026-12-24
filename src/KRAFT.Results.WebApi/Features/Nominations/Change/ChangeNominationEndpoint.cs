using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.Change;

internal static class ChangeNominationEndpoint
{
    internal const string Name = "ChangeNomination";

    internal static RouteGroupBuilder MapChangeNominationEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/{nominationId:int}", static async (
            [FromRoute] string slug,
            [FromRoute] int nominationId,
            [FromBody] ChangeNominationCommand command,
            [FromServices] ChangeNominationHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, nominationId, command, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Changes a registration's age category and weight class.")
        .WithDescription("Open through the 14th day before the meet, while the lifter has no result in it. Keeps who changed it last and when.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
