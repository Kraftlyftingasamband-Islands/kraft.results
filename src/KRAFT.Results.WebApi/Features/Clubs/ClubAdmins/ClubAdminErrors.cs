using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;

internal static class ClubAdminErrors
{
    internal const string ClubNotIcelandicCode = ErrorCodes.ClubAdminsClubNotIcelandic;
    internal const string LastClubAdminCode = ErrorCodes.ClubAdminsLastClubAdmin;
    internal const string AthleteNotInClubCode = ErrorCodes.ClubAdminsAthleteNotInClub;
    internal const string ForbiddenCode = ErrorCodes.ClubAdminsForbidden;

    internal static readonly Error ClubNotIcelandic = new(
        ClubNotIcelandicCode,
        "Only an Icelandic club can have club admins.");

    internal static readonly Error LastClubAdmin = new(
        LastClubAdminCode,
        "The user is the club's last admin. Confirm to leave the club without an admin.");

    internal static readonly Error AthleteNotInClub = new(
        AthleteNotInClubCode,
        "The user's athlete is not in the club today or at a later recorded date.");

    internal static readonly Error Forbidden = new(
        ForbiddenCode,
        "Only a global admin or an admin of the club can do this.");
}
