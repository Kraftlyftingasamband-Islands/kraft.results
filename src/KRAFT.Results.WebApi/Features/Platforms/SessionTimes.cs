namespace KRAFT.Results.WebApi.Features.Platforms;

// The times of one session, all worked out from its weigh-in start. EstimatedStarts holds the groups with lifters that are
// not the first on their platform, by group id.
internal sealed record class SessionTimes(
    DateTime WeighInFrom,
    bool IsSuggested,
    DateTime WeighInTo,
    DateTime StartsAt,
    DateTime ExpectedEnd,
    IReadOnlyDictionary<int, DateTime> EstimatedStarts)
{
    internal DateTime? EstimatedStartOf(LiftingGroup group) => EstimatedStarts.TryGetValue(group.LiftingGroupId, out DateTime start) ? start : null;
}
