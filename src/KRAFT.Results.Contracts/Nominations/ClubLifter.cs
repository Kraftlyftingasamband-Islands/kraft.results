namespace KRAFT.Results.Contracts.Nominations;

// Refusals holds the error code of every rule the lifter fails, in the order the server checks them.
public sealed record class ClubLifter(
    string AthleteSlug,
    string Name,
    int? BirthYear,
    ClubLifterStatus Status,
    IReadOnlyList<string> Refusals,
    DateOnly? JoinedOn,
    DateOnly? MemberRequiredFrom,
    IReadOnlyList<NominationAgeCategoryOption> Options);
