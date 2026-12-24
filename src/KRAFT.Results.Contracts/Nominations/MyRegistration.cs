using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Contracts.Nominations;

// A registration of the caller's own athlete for a meet that has not ended, as the lifter sees it.
// Ineligibility holds the error code of every rule the lifter no longer passes, only on an active registration;
// RemovalReason is set only when KRAFT removed it.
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
    DateOnly MemberRequiredFrom);
