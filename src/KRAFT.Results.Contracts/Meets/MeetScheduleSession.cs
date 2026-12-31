namespace KRAFT.Results.Contracts.Meets;

// A session ("mótshluti") with its times in Icelandic time, which is UTC all year (DOMAIN.md § Schedule). Every time is
// null while the session has no weigh-in start. StartsAt and ExpectedEnd are as announced. MovedStart is set when the
// session starts later than that, as the session before runs late, and IsMovedStartEstimate while it can still move; the
// groups' estimated starts follow it. Groups are in group order and hold lifters.
public sealed record class MeetScheduleSession(
    int SessionId,
    int Number,
    DateOnly Day,
    DateTime? WeighInFrom,
    bool IsWeighInSuggested,
    DateTime? WeighInTo,
    DateTime? StartsAt,
    DateTime? ExpectedEnd,
    DateTime? MovedStart,
    bool IsMovedStartEstimate,
    IReadOnlyList<MeetScheduleGroup> Groups);
