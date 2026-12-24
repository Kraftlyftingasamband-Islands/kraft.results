using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.Withdraw;

internal static class WithdrawAthleteClaimEndpoint
{
    internal const string Name = "WithdrawAthleteClaim";

    internal static RouteGroupBuilder MapWithdrawAthleteClaimEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{claimId:int}/withdraw", static async (
            [FromRoute] int claimId,
            [FromServices] WithdrawAthleteClaimHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(claimId, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: AthleteClaimErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Withdraws the caller's own waiting claim.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
