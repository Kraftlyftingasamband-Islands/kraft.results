using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Contracts.Nominations;

// A registration of the caller's own athlete for a meet that has not ended, as the lifter sees it.
// Ineligibility holds the error code of every rule the lifter no longer passes, only on an active registration;
// RemovalReason is set only when KRAFT removed it, DeclineReason only when the club declined a request with a reason.
// AnswerBy is the last day the club may answer a request (the registration deadline).
// AgeCategorySlug and WeightCategoryId are the classes registered or asked for; Options are the classes the lifter may
// change a waiting request to, empty unless Status is Waiting.
public sealed record class MyRegistration(
    string MeetSlug,
    string MeetTitle,
    DateOnly StartDate,
    MeetAgeGroups AgeGroups,
    string AgeCategory,
    string WeightCategory,
    MyRegistrationStatus Status,
    string? RemovalReason,
    IReadOnlyList<string> Ineligibility,
    DateOnly? JoinedOn,
    DateOnly MemberRequiredFrom,
    int NominationId,
    DateOnly AnswerBy,
    string? DeclineReason,
    string AgeCategorySlug,
    int WeightCategoryId,
    IReadOnlyList<NominationAgeCategoryOption> Options);
