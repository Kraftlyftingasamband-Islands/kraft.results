using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Users;

namespace KRAFT.Results.WebApi.Features.Nominations;

internal static class NominationErrorResults
{
    internal static IResult ToHttpResult(Error error) =>
        error.Code switch
        {
            UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
            MeetErrors.MeetNotFoundCode
                or AthleteErrors.AthleteNotFoundCode
                or ClubErrors.ClubNotFoundCode
                or ErrorCodes.NominationsNotFound => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
            ClubAdminErrors.ForbiddenCode
                or MeetOperatorErrors.ForbiddenCode
                or MeetOperatorErrors.MeetEndedCode
                or ErrorCodes.NominationsAthleteNotInClub
                or ErrorCodes.NominationsNoLinkedAthlete => TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: error.Code,
                detail: error.Description),
            ErrorCodes.NominationsAgeCategoryNotOffered
                or ErrorCodes.NominationsWeightCategoryNotOffered
                or ErrorCodes.NominationsRemovalReasonRequired
                or ErrorCodes.NominationsDeclineReasonTooLong
                or ErrorCodes.KennitalaInvalid => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
            _ => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
        };
}
