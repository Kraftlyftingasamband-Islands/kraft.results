using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.Remove;

internal static class RemoveNominationEndpoint
{
    internal const string Name = "RemoveNomination";

    internal static RouteGroupBuilder MapRemoveNominationEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{nominationId:int}/removal", static async (
            [FromRoute] string slug,
            [FromRoute] int nominationId,
            [FromBody] RemoveNominationCommand command,
            [FromServices] RemoveNominationHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, nominationId, command, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Removes a registration on KRAFT's behalf, with a reason.")
        .WithDescription("Global admins only. The reason (1 to 200 characters) is kept and shown to the club's admins. Refused while the lifter has a result in the meet.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
