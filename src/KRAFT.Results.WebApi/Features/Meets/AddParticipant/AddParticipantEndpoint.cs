using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Users;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Meets.AddParticipant;

internal static class AddParticipantEndpoint
{
    internal const string Name = "AddParticipant";

    internal static RouteGroupBuilder MapAddParticipantEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{meetId:int}/participants", static async (
            [FromRoute] int meetId,
            [FromBody] AddParticipantCommand command,
            [FromServices] AddParticipantHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<int> result = await handler.Handle(meetId, command, cancellationToken);

            return result.Match<IResult>(
                success: participationId => TypedResults.Created($"/meets/{meetId}/participants/{participationId}", new AddParticipantResponse(participationId)),
                failure: error => error.Code switch
                {
                    MeetErrors.MeetNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    AthleteErrors.AthleteNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    MeetErrors.AthleteAlreadyRegisteredCode => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
                    MeetErrors.OutsideRegisteredWeightClassCode => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
                    MeetErrors.AgeGroupNotOfferedCode or MeetErrors.DateOfBirthMissingCode => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
                    MeetErrors.AgeCategoryNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    MeetErrors.NoMatchingWeightCategoryCode => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                    MeetOperatorErrors.ForbiddenCode or MeetOperatorErrors.MeetEndedCode => TypedResults.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: error.Code,
                        detail: error.Description),
                    UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
                    _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                });
        })
        .WithName(Name)
        .WithSummary("Adds a participant to a meet.")
        .WithDescription("Weighs an athlete in at a meet. An athlete registered for the meet keeps the registered weight class and age category, and the registration is attached to the participation. Anyone else is entered in an age category the meet's age groups cover. A meet operator may, up to the meet's last day, only weigh in an athlete with an active registration in a domestic meet.")
        .Produces<AddParticipantResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization();

        return endpoints;
    }
}
