namespace KRAFT.Results.Contracts.Meets;

// A session ("mótshluti") with its times in Icelandic time, which is UTC all year (DOMAIN.md § Schedule). Every time is
// null while the session has no weigh-in start. StartsAt is as announced. ExpectedEnd follows the marks, and is null also
// when there is none to show. MovedStart is set when the session starts later than announced, as the session before runs
// late, and IsMovedStartEstimate while it can still move. Groups are in group order and hold lifters.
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
