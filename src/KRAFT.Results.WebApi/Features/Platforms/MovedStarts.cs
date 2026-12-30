using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms.Live;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

// The starts of a day's sessions moved by a late running session before them (DOMAIN.md § Schedule). Worked out from the
// lifts left when read, and never stored.
internal static class MovedStarts
{
    private static readonly TimeSpan LongestPlannedGap = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan EstimateStep = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan FinalStep = TimeSpan.FromMinutes(1);

    // The moved starts of today's sessions by session id; a session that starts as announced is left out.
    internal static IReadOnlyDictionary<int, MovedStart> Calculate(
        IReadOnlyList<LiftingSession> sessions,
        IReadOnlyList<LiftingGroup> groups,
        MeetTimetable timetable,
        IReadOnlyList<Discipline> disciplines,
        IReadOnlyList<OrderLifter> lifters,
        IReadOnlyList<OrderAttempt> attempts,
        OrderActions actions,
        DateOnly today)
    {
        Dictionary<int, MovedStart> moved = [];
        SessionTimes? timesBefore = null;
        SessionEnd? endBefore = null;

        foreach (LiftingSession session in sessions.Where(s => s.Day == today).OrderBy(s => s.Number))
        {
            SessionTimes? times = timetable.For(session);
            MovedStart? late = times is not null && timesBefore is not null && endBefore is not null
                ? Move(times.StartsAt, timesBefore.ExpectedEnd, endBefore)
                : null;

            if (late is not null)
            {
                moved[session.LiftingSessionId] = late;
            }

            timesBefore = times;
            endBefore = times is null
                ? null
                : EndOf([.. groups.Where(g => g.LiftingSessionId == session.LiftingSessionId)], times, late);
        }

        return moved;

        // Null while nothing can move: no lift of the session has a judged time and its own start stands, or lifts are
        // done without one, as when results are typed on the results page.
        SessionEnd? EndOf(List<LiftingGroup> session, SessionTimes times, MovedStart? late)
        {
            HashSet<int> groupIds = [.. session.Select(g => g.LiftingGroupId)];
            Dictionary<int, int> groupByLifter = lifters
                .Where(l => groupIds.Contains(l.GroupId))
                .ToDictionary(l => l.ParticipationId, l => l.GroupId);
            List<OrderAttempt> done = [.. attempts.Where(a => groupByLifter.ContainsKey(a.ParticipationId))];

            if (done.Max(a => a.JudgedAt) is not DateTime newest)
            {
                return done.Count == 0 && late is not null
                    ? new SessionEnd(times.ExpectedEnd + (late.Start - times.StartsAt), IsEstimate: true)
                    : null;
            }

            DateTime start = late?.Start ?? times.StartsAt;
            DateTime latest = DateTime.MinValue;
            bool hasLiftsLeft = false;

            foreach (IGrouping<int, LiftingGroup> onPlatform in session.GroupBy(g => g.PlatformId))
            {
                HashSet<int> platformGroups = [.. onPlatform.Select(g => g.LiftingGroupId)];
                HashSet<int> platformLifters = [.. groupByLifter.Where(l => platformGroups.Contains(l.Value)).Select(l => l.Key)];
                TimeSpan left = TimeLeft(platformGroups, platformLifters);
                DateTime from = done.Where(a => platformLifters.Contains(a.ParticipationId)).Max(a => a.JudgedAt) ?? start;
                DateTime end = RoundUp(from + left, EstimateStep);
                latest = end > latest ? end : latest;
                hasLiftsLeft |= left > TimeSpan.Zero;
            }

            return hasLiftsLeft
                ? new SessionEnd(latest, IsEstimate: true)
                : new SessionEnd(RoundUp(newest, FinalStep), IsEstimate: false);
        }

        // Each unfinished lift of each group takes the share of its time that is left, and a lift not yet begun its break.
        TimeSpan TimeLeft(HashSet<int> platformGroups, HashSet<int> platformLifters)
        {
            Dictionary<int, int> competing = lifters
                .Where(l => platformGroups.Contains(l.GroupId) && !actions.Withdrawn.Contains(l.ParticipationId))
                .CountBy(l => l.GroupId)
                .ToDictionary();
            TimeSpan breakBetweenLifts = SessionTimeline.BreakBetweenLifts(competing.Count);
            TimeSpan left = TimeSpan.Zero;
            Discipline first = disciplines.Min();

            foreach (Discipline lift in disciplines)
            {
                TimeSpan inLift = TimeSpan.FromTicks(competing.Sum(group =>
                    GroupDurationEstimate.ForOneLift(group.Value, disciplines.Count).Ticks
                    * GroupProgress.LiftsLeft(group.Key, lift, lifters, attempts, actions)
                    / (group.Value * GroupDurationEstimate.Rounds)));

                if (inLift == TimeSpan.Zero)
                {
                    continue;
                }

                bool hasBegun = attempts.Any(a => a.Discipline == lift && platformLifters.Contains(a.ParticipationId))
                    || actions.Skips.Any(s => s.Discipline == lift && platformLifters.Contains(s.ParticipationId));

                left += lift == first || hasBegun ? inLift : inLift + breakBetweenLifts;
            }

            return left;
        }
    }

    // As Calculate, with the lifters, attempts and table actions of the whole meet.
    internal static async Task<IReadOnlyDictionary<int, MovedStart>> LoadAsync(
        ResultsDbContext dbContext,
        int meetId,
        IReadOnlyList<LiftingSession> sessions,
        IReadOnlyList<LiftingGroup> groups,
        MeetTimetable timetable,
        IReadOnlyList<Discipline> disciplines,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        // The first session of a day has nothing before it.
        if (sessions.Count(s => s.Day == today) < 2)
        {
            return new Dictionary<int, MovedStart>();
        }

        List<Participation> participations = await dbContext.Set<Participation>()
            .AsNoTracking()
            .Include(p => p.Attempts)
            .Where(p => p.MeetId == meetId && p.LiftingGroupId != null)
            .ToListAsync(cancellationToken);

        List<PlatformAction> actions = await dbContext.Set<PlatformAction>()
            .AsNoTracking()
            .Where(a => a.UndoneAt == null && dbContext.Set<Platform>().Any(p => p.PlatformId == a.PlatformId && p.MeetId == meetId))
            .OrderBy(a => a.CreatedAt)
            .ThenBy(a => a.PlatformActionId)
            .ToListAsync(cancellationToken);

        return Calculate(
            sessions,
            groups,
            timetable,
            disciplines,
            [.. participations.Select(p => new OrderLifter(p.ParticipationId, p.LiftingGroupId!.Value, p.LotNo, string.Empty))],
            [.. participations.SelectMany(p => p.Attempts).Select(a => new OrderAttempt(a.ParticipationId, a.Discipline, a.Round, a.Weight, a.Good, a.JudgedAt))],
            OrderActions.Of(actions, extras: []),
            today);
    }

    // The planned gap follows the end of the session before, between none and 30 minutes of it.
    private static MovedStart? Move(DateTime announced, DateTime expectedEndBefore, SessionEnd endBefore)
    {
        long gap = Math.Clamp((announced - expectedEndBefore).Ticks, 0, LongestPlannedGap.Ticks);
        DateTime start = endBefore.At.AddTicks(gap);

        return start > announced ? new MovedStart(start, endBefore.IsEstimate) : null;
    }

    private static DateTime RoundUp(DateTime time, TimeSpan step) =>
        time.Ticks % step.Ticks is long over and > 0 ? time.AddTicks(step.Ticks - over) : time;

    private sealed record class SessionEnd(DateTime At, bool IsEstimate);
}
