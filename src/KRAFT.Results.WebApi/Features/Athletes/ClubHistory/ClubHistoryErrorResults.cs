using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

internal static class ClubHistoryErrorResults
{
    internal static IResult ToHttpResult(Error error) =>
        error.Code switch
        {
            AthleteErrors.AthleteNotFoundCode or ClubHistoryErrors.EntryNotFoundCode =>
                TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
            string code when ClubHistoryErrors.IsConflict(code) =>
                TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
            _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
        };
}
