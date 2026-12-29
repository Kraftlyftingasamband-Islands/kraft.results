namespace KRAFT.Results.Contracts.Nominations;

// A global admin's check of one lifter before registering. Refusals holds every rule's error code except a
// missing kennitala; NeedsBoardExemption says "Undanþága stjórnar" would let the lifter past every one of them.
// SuggestedWeightCategoryId is the class of the latest recent result, offered by the meet or not; null when no class is offered.
public sealed record class NominationCandidateCheck(
    string AthleteSlug,
    string Name,
    string? ClubTitle,
    IReadOnlyList<string> Refusals,
    bool NeedsBoardExemption,
    DateOnly? JoinedOn,
    DateOnly MemberRequiredFrom,
    IReadOnlyList<NominationAgeCategoryOption> Options,
    int? SuggestedWeightCategoryId = null);
