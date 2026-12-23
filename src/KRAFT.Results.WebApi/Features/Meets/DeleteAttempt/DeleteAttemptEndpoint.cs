using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Meets.DeleteAttempt;

internal static class DeleteAttemptEndpoint
{
    internal const string Name = "DeleteAttempt";

    internal static RouteGroupBuilder MapDeleteAttemptEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapDelete("/{meetId:int}/participants/{participationId:int}/attempts/{discipline:int}/{round:int}", static async (
            [FromRoute] int meetId,
            [FromRoute] int participationId,
            [FromRoute] int discipline,
            [FromRoute] short round,
            [FromServices] DeleteAttemptHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(meetId, participationId, (Discipline)discipline, round, cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.NoContent(),
                failure: error => error.Code switch
                {
                    MeetErrors.ParticipationNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                });
        })
        .WithName(Name)
        .WithSummary("Deletes an attempt of a participation.")
        .WithDescription("Removes the attempt in the given discipline and round, then recalculates totals, places and records. Succeeds without change when no attempt exists there.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
