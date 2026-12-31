using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Meets.RemovePlace;

internal static class RemovePlaceEndpoint
{
    internal const string Name = "RemovePlace";

    internal static RouteGroupBuilder MapRemovePlaceEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapDelete("/{meetId:int}/participants/{participationId:int}/place", static async (
            [FromRoute] int meetId,
            [FromRoute] int participationId,
            [FromServices] RemovePlaceHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(meetId, participationId, cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.NoContent(),
                failure: error => error.Code switch
                {
                    MeetErrors.ParticipationNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    MeetErrors.PlaceIsAutomaticCode => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
                    UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
                    _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                });
        })
        .WithName(Name)
        .WithSummary("Removes the typed place of a participation.")
        .WithDescription("Sets the place to 0 at a meet that does not calculate places. Succeeds without change when the place is already 0.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
