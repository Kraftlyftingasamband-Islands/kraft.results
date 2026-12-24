using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.Undo;

internal static class UndoAthleteClaimEndpoints
{
    internal const string UndoName = "UndoAthleteClaim";
    internal const string UndoMineName = "UndoMyAthlete";

    internal static RouteGroupBuilder MapUndoAthleteClaimEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{claimId:int}/undo", static async (
            [FromRoute] int claimId,
            [FromServices] UndoAthleteClaimHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.HandleById(claimId, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: AthleteClaimErrorResults.ToHttpResult);
        })
        .WithName(UndoName)
        .WithSummary("Undoes an approved link between a user and an athlete.")
        .WithDescription("Open to global admins and to admins of the athlete's current club.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }

    internal static RouteGroupBuilder MapUndoMyAthleteEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/me/athlete/undo", static async (
            [FromServices] UndoAthleteClaimHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.HandleMine(cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: AthleteClaimErrorResults.ToHttpResult);
        })
        .WithName(UndoMineName)
        .WithSummary("Ends the link between the caller and their athlete.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization();

        return endpoints;
    }
}
