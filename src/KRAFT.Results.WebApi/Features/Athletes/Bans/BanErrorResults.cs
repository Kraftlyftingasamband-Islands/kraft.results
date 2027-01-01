using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;

namespace KRAFT.Results.WebApi.Features.Athletes.Bans;

internal static class BanErrorResults
{
    internal static IResult ToHttpResult(Error error) =>
        error.Code switch
        {
            UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
            AthleteErrors.AthleteNotFoundCode or BanErrors.NotFoundCode =>
                TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
            ErrorCodes.BansDuplicate => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
            _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
        };
}
