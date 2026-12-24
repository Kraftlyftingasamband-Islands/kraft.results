namespace KRAFT.Results.Contracts.Nominations;

// Refusals holds the error code of every rule the lifter fails, in the order the server checks them.
// CorrectableEntry is set when the lifter is refused for time in a club and the club may correct the joining date.
public sealed record class ClubLifter(
    string AthleteSlug,
    string Name,
    int? BirthYear,
    ClubLifterStatus Status,
    IReadOnlyList<string> Refusals,
    DateOnly? JoinedOn,
    DateOnly? MemberRequiredFrom,
    IReadOnlyList<NominationAgeCategoryOption> Options,
    CorrectableClubHistoryEntry? CorrectableEntry = null);
