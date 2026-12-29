using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Users;

namespace KRAFT.Results.WebApi.Features.Platforms;

internal static class PreparationErrorResults
{
    internal static IResult ToHttpResult(Error error) =>
        error.Code switch
        {
            UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
            MeetErrors.MeetNotFoundCode
                or ErrorCodes.PreparationLifterNotFound
                or ErrorCodes.PreparationGroupNotFound
                or ErrorCodes.PreparationPlatformNotFound
                or ErrorCodes.PreparationSessionNotFound
                or ErrorCodes.ScheduleNotPublished => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
            MeetOperatorErrors.ForbiddenCode or MeetOperatorErrors.MeetEndedCode => TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: error.Code,
                detail: error.Description),
            ErrorCodes.PreparationLotNumberMustBePositive
                or ErrorCodes.PreparationDayOutsideMeet
                or ErrorCodes.PreparationSessionsOutOfOrder => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
            _ => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
        };
}
