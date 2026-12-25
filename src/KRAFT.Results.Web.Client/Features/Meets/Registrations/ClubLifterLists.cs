using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Nominations;

namespace KRAFT.Results.Web.Client.Features.Meets.Registrations;

internal static class ClubLifterLists
{
    private static readonly HashSet<string> FixableRefusals =
    [
        ErrorCodes.NominationsMembershipTooShort,
        ErrorCodes.NominationsDateOfBirthMissing,
        ErrorCodes.NominationsKennitalaMissing,
    ];

    // A lifter the club can fix (a missing kennitala or date of birth, or a joining date it may correct) stays open
    // whether recent or not.
    internal static ClubLifterList Of(ClubLifter lifter) => lifter.Status switch
    {
        ClubLifterStatus.Registrable => lifter.IsRecent ? ClubLifterList.Open : ClubLifterList.NotRecent,
        ClubLifterStatus.LacksKennitala => ClubLifterList.Open,
        _ when lifter.CorrectableEntry is not null
            && lifter.Refusals.Contains(ErrorCodes.NominationsMembershipTooShort)
            && lifter.Refusals.All(FixableRefusals.Contains) => ClubLifterList.Open,
        _ => ClubLifterList.Hidden,
    };
}
