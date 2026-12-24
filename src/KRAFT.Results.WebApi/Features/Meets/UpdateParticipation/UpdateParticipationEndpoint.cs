using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Meets.UpdateParticipation;

internal static class UpdateParticipationEndpoint
{
    internal const string Name = "UpdateParticipation";

    internal static RouteGroupBuilder MapUpdateParticipationEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPatch("/{meetId:int}/participations/{participationId:int}", static async (
            [FromRoute] int meetId,
            [FromRoute] int participationId,
            [FromBody] UpdateParticipationCommand command,
            [FromServices] UpdateParticipationHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(meetId, participationId, command, cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.NoContent(),
                failure: error => error.Code switch
                {
                    MeetErrors.ParticipationNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    MeetErrors.AgeCategoryNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    MeetErrors.OutsideRegisteredWeightClassCode => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
                    UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
                    _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                });
        })
        .WithName(Name)
        .WithSummary("Updates the body weight, club and age category of a participation.")
        .WithDescription("Saves the body weight, club and age category of a participation together, or none of them.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
