using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.Decline;

internal static class DeclineNominationRequestEndpoint
{
    internal const string Name = "DeclineNominationRequest";

    internal static RouteGroupBuilder MapDeclineNominationRequestEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{nominationId:int}/decline", static async (
            [FromRoute] string slug,
            [FromRoute] int nominationId,
            [FromBody] DeclineNominationRequestCommand command,
            [FromServices] DeclineNominationRequestHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, nominationId, command, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Declines a lifter's request to be registered.")
        .WithDescription("Open to global admins and to the admins of the lifter's club on the meet date, until the registration deadline. The lifter sees the optional reason.")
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
