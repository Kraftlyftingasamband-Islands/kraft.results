using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.ChangeRequest;

internal static class ChangeNominationRequestEndpoint
{
    internal const string Name = "ChangeNominationRequest";

    internal static RouteGroupBuilder MapChangeNominationRequestEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/requests/{nominationId:int}", static async (
            [FromRoute] string slug,
            [FromRoute] int nominationId,
            [FromBody] ChangeNominationRequestCommand command,
            [FromServices] ChangeNominationRequestHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, nominationId, command, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Changes the age category and weight class of the caller's own waiting request.")
        .WithDescription("Open to the user who asked, while the request waits and has not lapsed. The classes must be offered to the lifter.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
