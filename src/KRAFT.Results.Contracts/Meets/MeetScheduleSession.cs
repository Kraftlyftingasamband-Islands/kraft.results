namespace KRAFT.Results.Contracts.Meets;

// A session ("mótshluti") with its times in Icelandic time, which is UTC all year (DOMAIN.md § Schedule). Every time is
// null while the session has no weigh-in start. Groups are in group order and hold lifters.
public sealed record class MeetScheduleSession(
    int SessionId,
    int Number,
    DateOnly Day,
    DateTime? WeighInFrom,
    bool IsWeighInSuggested,
    DateTime? WeighInTo,
    DateTime? StartsAt,
    DateTime? ExpectedEnd,
    IReadOnlyList<MeetScheduleGroup> Groups);
