using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.Approve;

internal static class ApproveNominationRequestEndpoint
{
    internal const string Name = "ApproveNominationRequest";

    internal static RouteGroupBuilder MapApproveNominationRequestEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{nominationId:int}/approval", static async (
            [FromRoute] string slug,
            [FromRoute] int nominationId,
            [FromBody] ApproveNominationRequestCommand command,
            [FromServices] ApproveNominationRequestHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, nominationId, command, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Approves a lifter's request to be registered.")
        .WithDescription("Open to global admins and to the admins of the lifter's club on the meet date, until the registration deadline. The record becomes the registration.")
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
