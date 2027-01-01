namespace KRAFT.Results.WebApi.Features.Platforms;

// The times of one session, all worked out from its weigh-in start. EstimatedStarts holds the groups with lifters that are
// not the first on their platform, by group id. LiftStarts holds each group with lifters' start of every lift, and
// PlatformLifts each lift from the start of the platform's first group to the end of its last, by platform id.
// AwardsUntil is null without an awards allowance, and EarliestNextStart when no session follows on the same day.
internal sealed record class SessionTimes(
    DateTime WeighInFrom,
    bool IsSuggested,
    DateTime WeighInTo,
    DateTime StartsAt,
    DateTime ExpectedEnd,
    IReadOnlyDictionary<int, DateTime> EstimatedStarts,
    IReadOnlyDictionary<int, IReadOnlyList<DateTime>> LiftStarts,
    IReadOnlyDictionary<int, IReadOnlyList<LiftSpan>> PlatformLifts,
    DateTime? AwardsUntil)
{
    internal DateTime? EarliestNextStart { get; init; }

    internal DateTime? EstimatedStartOf(LiftingGroup group) => EstimatedStarts.TryGetValue(group.LiftingGroupId, out DateTime start) ? start : null;
}
