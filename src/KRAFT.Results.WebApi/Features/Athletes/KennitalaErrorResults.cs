using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;

namespace KRAFT.Results.WebApi.Features.Athletes;

internal static class KennitalaErrorResults
{
    internal static IResult ToHttpResult(Error error) =>
        error.Code switch
        {
            UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
            AthleteErrors.AthleteNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
            ErrorCodes.KennitalaForbidden or ErrorCodes.KennitalaOnlyGlobalAdminChanges => TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: error.Code,
                detail: error.Description),
            ErrorCodes.KennitalaTaken => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
            _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
        };
}
