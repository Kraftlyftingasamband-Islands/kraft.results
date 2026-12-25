namespace KRAFT.Results.Contracts.Nominations;

// Refusals holds the error code of every rule the lifter fails, in the order the server checks them.
// CorrectableEntry is set when the lifter is refused for time in a club and the club may correct the joining date.
// SuggestedWeightCategoryId is the class of the lifter's latest recent result, from the meet that started on
// SuggestedFromMeetOn, whether or not this meet offers it; both are set only for registrable lifters.
// IsRecent is set when the lifter competed this year or last, or started their club entry then (DOMAIN.md § Registration).
public sealed record class ClubLifter(
    string AthleteSlug,
    string Name,
    int? BirthYear,
    ClubLifterStatus Status,
    IReadOnlyList<string> Refusals,
    DateOnly? JoinedOn,
    DateOnly? MemberRequiredFrom,
    IReadOnlyList<NominationAgeCategoryOption> Options,
    CorrectableClubHistoryEntry? CorrectableEntry = null,
    int? SuggestedWeightCategoryId = null,
    DateOnly? SuggestedFromMeetOn = null,
    bool IsRecent = false);
