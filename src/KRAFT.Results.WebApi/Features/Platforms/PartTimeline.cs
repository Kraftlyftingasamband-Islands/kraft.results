namespace KRAFT.Results.WebApi.Features.Platforms;

// The expected run of one platform's part of the day (DOMAIN.md § Schedule). Groups take turns lift by lift: a group
// starts a lift when the group before it finishes that lift, and not before its own start for the first lift. The
// first group starts the next lift after a break once the last group has finished.
internal sealed record class PartTimeline(IReadOnlyList<DateTime> Starts, DateTime End)
{
    internal static readonly TimeSpan BreakBetweenLifts = TimeSpan.FromMinutes(10);
    internal static readonly TimeSpan BreakBetweenLiftsForOneGroup = TimeSpan.FromMinutes(20);
    internal static readonly TimeSpan BetweenParts = TimeSpan.FromMinutes(30);

    // Groups in group order. A group without a start is expected to start when the one before it finishes its first
    // lift; null when the first group has no start.
    internal static PartTimeline? Simulate(IReadOnlyList<TimelineGroup> groups, int lifts)
    {
        if (groups.Count == 0 || groups[0].StartsAt is not DateTime firstStart)
        {
            return null;
        }

        TimeSpan breakBetweenLifts = groups.Count == 1 ? BreakBetweenLiftsForOneGroup : BreakBetweenLifts;
        List<DateTime> starts = [];
        DateTime previousEnd = firstStart;

        for (int lift = 0; lift < Math.Max(lifts, 1); lift++)
        {
            if (lift > 0)
            {
                previousEnd += breakBetweenLifts;
            }

            for (int i = 0; i < groups.Count; i++)
            {
                DateTime start = previousEnd;

                if (lift == 0)
                {
                    start = groups[i].StartsAt is DateTime stored && (i == 0 || stored > previousEnd) ? stored : previousEnd;
                    starts.Add(start);
                }

                previousEnd = start + GroupDurationEstimate.ForOneLift(groups[i].Lifters, lifts);
            }
        }

        return new PartTimeline(starts, previousEnd);
    }
}
