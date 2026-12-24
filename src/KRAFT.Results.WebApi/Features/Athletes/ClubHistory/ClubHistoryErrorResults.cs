using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Users;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

internal static class ClubHistoryErrorResults
{
    internal static IResult ToHttpResult(Error error) =>
        error.Code switch
        {
            UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
            ClubAdminErrors.ForbiddenCode => TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: error.Code,
                detail: error.Description),
            AthleteErrors.AthleteNotFoundCode or ClubHistoryErrors.EntryNotFoundCode =>
                TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
            string code when ClubHistoryErrors.IsConflict(code) =>
                TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
            _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
        };
}
