using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;

internal static class ClubAdminErrors
{
    internal const string ClubNotIcelandicCode = "ClubAdmins.ClubNotIcelandic";
    internal const string LastClubAdminCode = "ClubAdmins.LastClubAdmin";

    internal static readonly Error ClubNotIcelandic = new(
        ClubNotIcelandicCode,
        "Only an Icelandic club can have club admins.");

    internal static readonly Error LastClubAdmin = new(
        LastClubAdminCode,
        "The user is the club's last admin. Confirm to leave the club without an admin.");
}
