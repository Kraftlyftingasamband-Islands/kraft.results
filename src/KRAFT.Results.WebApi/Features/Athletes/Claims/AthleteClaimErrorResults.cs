using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Users;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims;

internal static class AthleteClaimErrorResults
{
    internal static IResult ToHttpResult(Error error) =>
        error.Code switch
        {
            UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
            AthleteErrors.AthleteNotFoundCode or AthleteClaimErrors.NotFoundCode =>
                TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
            AthleteClaimErrors.NotOwnerCode
                or AthleteClaimErrors.OwnClaimCode
                or ClubAdminErrors.ForbiddenCode => TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: error.Code,
                detail: error.Description),
            AthleteClaimErrors.NotWaitingCode
                or AthleteClaimErrors.NotApprovedCode
                or AthleteClaimErrors.AthleteLinkedCode
                or AthleteClaimErrors.UserHasClaimCode
                or AthleteClaimErrors.ClubAdminOfOtherClubCode =>
                TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
            _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
        };
}
