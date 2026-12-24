using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.Withdraw;

internal static class WithdrawNominationEndpoint
{
    internal const string Name = "WithdrawNomination";

    internal static RouteGroupBuilder MapWithdrawNominationEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapDelete("/{nominationId:int}", static async (
            [FromRoute] string slug,
            [FromRoute] int nominationId,
            [FromServices] WithdrawNominationHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, nominationId, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Withdraws a registration.")
        .WithDescription("Keeps the record with who withdrew it and when. Refused once the meet has started.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
