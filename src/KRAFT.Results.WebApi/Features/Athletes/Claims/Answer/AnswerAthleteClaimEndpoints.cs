using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.Answer;

internal static class AnswerAthleteClaimEndpoints
{
    internal const string ApproveName = "ApproveAthleteClaim";
    internal const string RejectName = "RejectAthleteClaim";

    internal static RouteGroupBuilder MapAnswerAthleteClaimEndpoints(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{claimId:int}/approve", static async (
            [FromRoute] int claimId,
            [FromServices] ApproveAthleteClaimHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(claimId, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: AthleteClaimErrorResults.ToHttpResult);
        })
        .WithName(ApproveName)
        .WithSummary("Approves a waiting claim and rejects every other waiting claim on the same athlete.")
        .WithDescription("Open to global admins and to admins of the athlete's current club, who cannot approve their own claim.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        endpoints.MapPost("/{claimId:int}/reject", static async (
            [FromRoute] int claimId,
            [FromServices] RejectAthleteClaimHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(claimId, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: AthleteClaimErrorResults.ToHttpResult);
        })
        .WithName(RejectName)
        .WithSummary("Rejects a waiting claim.")
        .WithDescription("Open to global admins and to admins of the athlete's current club.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
