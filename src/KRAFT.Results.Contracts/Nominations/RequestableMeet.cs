using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Contracts.Nominations;

// A meet open for registration that the caller's own athlete has no registration or unanswered request for.
// Refusals holds the error code of every rule the lifter fails; when empty, Options are the classes to ask for.
// AnswerBy is the last day the club may answer. ClubTitle is the lifter's club on the meet date.
public sealed record class RequestableMeet(
    string MeetSlug,
    string MeetTitle,
    DateOnly StartDate,
    bool IsChampionship,
    MeetAgeGroups AgeGroups,
    DateOnly AnswerBy,
    string? ClubTitle,
    bool HasKennitala,
    IReadOnlyList<string> Refusals,
    DateOnly? JoinedOn,
    DateOnly MemberRequiredFrom,
    IReadOnlyList<NominationAgeCategoryOption> Options);
