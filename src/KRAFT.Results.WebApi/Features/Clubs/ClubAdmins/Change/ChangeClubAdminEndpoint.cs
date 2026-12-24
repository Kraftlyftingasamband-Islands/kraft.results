using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Clubs.ClubAdmins.Change;

internal static class ChangeClubAdminEndpoint
{
    internal const string Name = "ChangeClubAdmin";

    internal static RouteGroupBuilder MapChangeClubAdminEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/{userId:int}/club-admin", static async (
            [FromRoute] int userId,
            [FromBody] ChangeClubAdminCommand command,
            [FromServices] ChangeClubAdminHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(userId, command.ClubId, command.Confirmed, cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.Ok(),
                failure: error => error.Code switch
                {
                    UserErrors.UserNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    ClubErrors.ClubNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    ClubAdminErrors.LastClubAdminCode or ClubAdminErrors.AthleteNotInClubCode =>
                        TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
                    UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
                    ClubAdminErrors.ForbiddenCode => TypedResults.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: error.Code,
                        detail: error.Description),
                    _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                });
        })
        .WithName(Name)
        .WithSummary("Appoints, moves or removes a user's club admin appointment.")
        .WithDescription("Makes the user admin of the given Icelandic club, or of no club when ClubId is null. Leaving a club without an admin needs Confirmed. A club admin may appoint users linked to an athlete of their club and remove the club's admins, but never its last one.")
        .Produces(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization();

        return endpoints;
    }
}
