using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims;

internal static class AthleteClaimErrors
{
    internal const string NotFoundCode = ErrorCodes.AthleteClaimsNotFound;
    internal const string NotWaitingCode = ErrorCodes.AthleteClaimsNotWaiting;
    internal const string NotApprovedCode = ErrorCodes.AthleteClaimsNotApproved;
    internal const string AthleteLinkedCode = ErrorCodes.AthleteClaimsAthleteLinked;
    internal const string UserHasClaimCode = ErrorCodes.AthleteClaimsUserHasClaim;
    internal const string NotOwnerCode = ErrorCodes.AthleteClaimsNotOwner;
    internal const string ClubAdminOfOtherClubCode = ErrorCodes.AthleteClaimsClubAdminOfOtherClub;
    internal const string OwnClaimCode = ErrorCodes.AthleteClaimsOwnClaim;

    internal static readonly Error NotFound = new(NotFoundCode, "Claim not found.");

    internal static readonly Error NotWaiting = new(NotWaitingCode, "The claim has already been answered or withdrawn.");

    internal static readonly Error NotApproved = new(NotApprovedCode, "The claim is not an approved link.");

    internal static readonly Error AthleteLinked = new(AthleteLinkedCode, "The athlete already belongs to a user.");

    internal static readonly Error UserHasClaim = new(UserHasClaimCode, "The user already has an athlete or a waiting claim.");

    internal static readonly Error ClubAdminOfOtherClub = new(
        ClubAdminOfOtherClubCode,
        "The user is admin of a club the athlete is not in today or at a later recorded date.");

    internal static readonly Error NotOwner = new(NotOwnerCode, "Only the user who made the claim can withdraw it.");

    internal static readonly Error OwnClaim = new(OwnClaimCode, "A club admin cannot approve their own claim.");
}
