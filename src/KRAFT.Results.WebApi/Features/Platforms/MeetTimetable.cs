using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

// The times of a meet's sessions (DOMAIN.md § Schedule), the only place that works them out. Only the typed weigh-in
// starts are stored; a session without one follows the expected end of the session before it on the same day.
internal sealed class MeetTimetable
{
    private static readonly TimeSpan WeighInLength = TimeSpan.FromMinutes(90);
    private static readonly TimeSpan FromWeighInToStart = TimeSpan.FromHours(2);
    private static readonly TimeSpan SuggestedStartStep = TimeSpan.FromMinutes(30);

    // Time for awards and clearing up.
    private static readonly TimeSpan AwardsAllowance = TimeSpan.FromMinutes(30);

    private readonly Dictionary<int, SessionTimes> _times = [];

    internal MeetTimetable(IEnumerable<LiftingSession> sessions, IReadOnlyList<LiftingGroup> groups, IReadOnlyDictionary<int, int> liftersByGroup, int lifts)
    {
        ILookup<int, LiftingGroup> groupsBySession = groups.ToLookup(g => g.LiftingSessionId);
        LiftingSession? before = null;

        foreach (LiftingSession session in sessions.OrderBy(s => s.Number))
        {
            DateTime? endBefore = before is not null && before.Day == session.Day ? For(before)?.ExpectedEnd : null;

            // A meet of one lift needs no allowance: its factor per attempt already leaves the time.
            bool allowsForAwards = lifts > 1
                && before is not null
                && groupsBySession[before.LiftingSessionId].Any(g => liftersByGroup.GetValueOrDefault(g.LiftingGroupId) > 0);
            DateTime? weighInFrom = session.TypedWeighInFrom ?? SuggestedWeighInFrom(endBefore, allowsForAwards);
            before = session;

            if (weighInFrom is DateTime from)
            {
                _times[session.LiftingSessionId] = Times(from, session.TypedWeighInFrom is null, groupsBySession[session.LiftingSessionId], liftersByGroup, lifts);
            }
        }

        LacksATimeForLifters = groups.Any(g => liftersByGroup.GetValueOrDefault(g.LiftingGroupId) > 0 && For(g.LiftingSessionId) is null);
    }

    internal DateTime? ExpectedEnd => _times.Values.Max(t => (DateTime?)t.ExpectedEnd);

    // Whether a session with lifters has no weigh-in start, typed or suggested.
    internal bool LacksATimeForLifters { get; }

    // The timetable as stored, with the lifters the preparation counts.
    internal static async Task<MeetTimetable> LoadAsync(ResultsDbContext dbContext, int meetId, int lifts, CancellationToken cancellationToken)
    {
        List<LiftingSession> sessions = await dbContext.Set<LiftingSession>()
            .AsNoTracking()
            .Where(s => s.MeetId == meetId)
            .ToListAsync(cancellationToken);

        List<LiftingGroup> groups = await dbContext.Set<LiftingGroup>()
            .AsNoTracking()
            .Where(g => g.MeetId == meetId)
            .ToListAsync(cancellationToken);

        return new MeetTimetable(sessions, groups, await PreparationLifters.CountByGroupAsync(dbContext, meetId, cancellationToken), lifts);
    }

    // Null while the session has no weigh-in start, typed or suggested.
    internal SessionTimes? For(LiftingSession session) => For(session.LiftingSessionId);

    internal SessionTimes? For(int liftingSessionId) => _times.GetValueOrDefault(liftingSessionId);

    // Lifting starts on the first hour or half hour at or after the expected end of the session before plus the awards
    // allowance, and without an allowance strictly after that end.
    private static DateTime? SuggestedWeighInFrom(DateTime? endBefore, bool allowsForAwards)
    {
        if (endBefore is not DateTime end)
        {
            return null;
        }

        DateTime earliest = allowsForAwards ? end + AwardsAllowance : end.AddTicks(1);
        long toNextStep = (SuggestedStartStep.Ticks - (earliest.Ticks % SuggestedStartStep.Ticks)) % SuggestedStartStep.Ticks;

        return earliest.AddTicks(toNextStep) - FromWeighInToStart;
    }

    private static SessionTimes Times(
        DateTime weighInFrom,
        bool isSuggested,
        IEnumerable<LiftingGroup> groups,
        IReadOnlyDictionary<int, int> liftersByGroup,
        int lifts)
    {
        DateTime start = weighInFrom + FromWeighInToStart;
        DateTime end = start;
        Dictionary<int, DateTime> estimatedStarts = [];

        foreach (IGrouping<int, LiftingGroup> onPlatform in groups.Where(g => liftersByGroup.GetValueOrDefault(g.LiftingGroupId) > 0).GroupBy(g => g.PlatformId))
        {
            List<LiftingGroup> inOrder = [.. onPlatform.OrderBy(g => g.Number)];
            SessionTimeline timeline = SessionTimeline.Simulate(start, [.. inOrder.Select(g => liftersByGroup[g.LiftingGroupId])], lifts);

            for (int i = 1; i < inOrder.Count; i++)
            {
                estimatedStarts[inOrder[i].LiftingGroupId] = timeline.Starts[i];
            }

            end = timeline.End > end ? timeline.End : end;
        }

        return new SessionTimes(weighInFrom, isSuggested, weighInFrom + WeighInLength, start, end, estimatedStarts);
    }
}
