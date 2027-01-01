namespace KRAFT.Results.Contracts.Platforms;

// A session ("mótshluti") with its times in Icelandic time, which is UTC all year (DOMAIN.md § Schedule). Every time is
// null while the session has no weigh-in start, typed or suggested. Timelines follow the plan, one for each platform with
// lifters, in platform order. AwardsUntil is null without an awards allowance, and EarliestNextStart when no session
// follows on the same day. Groups are in group order.
public sealed record class PreparationSession(
    int SessionId,
    int Number,
    DateOnly Day,
    DateTime? WeighInFrom,
    bool IsWeighInSuggested,
    DateTime? WeighInTo,
    DateTime? StartsAt,
    DateTime? ExpectedEnd,
    IReadOnlyList<PreparationTimeline> Timelines,
    DateTime? AwardsUntil,
    DateTime? EarliestNextStart,
    IReadOnlyList<PreparationGroup> Groups);
