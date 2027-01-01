namespace KRAFT.Results.WebApi.Features.Platforms;

// The expected run of a session on one platform (DOMAIN.md § Schedule). Groups take turns lift by lift: a group starts a
// lift when the group before it finishes that lift, and the first group starts the next lift after a break once the last
// group has finished. Lifts holds each group's lifts in lifting order, none for a group without lifters.
internal sealed record class SessionTimeline(IReadOnlyList<DateTime> Starts, IReadOnlyList<IReadOnlyList<LiftSpan>> Lifts, DateTime End)
{
    private static readonly TimeSpan BreakForSeveralGroups = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan BreakForOneGroup = TimeSpan.FromMinutes(20);

    internal static TimeSpan BreakBetweenLifts(int groupsWithLifters) => groupsWithLifters switch
    {
        <= 0 => TimeSpan.Zero,
        1 => BreakForOneGroup,
        _ => BreakForSeveralGroups,
    };

    // The lifter counts are in group order. A group without lifters takes no time and gives no break.
    internal static SessionTimeline Simulate(DateTime start, IReadOnlyList<int> lifters, int lifts)
    {
        TimeSpan breakBetweenLifts = BreakBetweenLifts(lifters.Count(l => l > 0));
        List<DateTime> starts = [];
        List<List<LiftSpan>> spans = [.. lifters.Select(_ => new List<LiftSpan>())];
        DateTime previousEnd = start;

        for (int lift = 0; lift < Math.Max(lifts, 1); lift++)
        {
            if (lift > 0)
            {
                previousEnd += breakBetweenLifts;
            }

            for (int group = 0; group < lifters.Count; group++)
            {
                if (lift == 0)
                {
                    starts.Add(previousEnd);
                }

                DateTime end = previousEnd + GroupDurationEstimate.ForOneLift(lifters[group], lifts);

                if (lifters[group] > 0)
                {
                    spans[group].Add(new LiftSpan(previousEnd, end));
                }

                previousEnd = end;
            }
        }

        return new SessionTimeline(starts, spans, previousEnd);
    }
}
