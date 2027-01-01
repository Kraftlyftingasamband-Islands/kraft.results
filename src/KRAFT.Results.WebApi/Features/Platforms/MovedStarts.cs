using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms.Live;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

// The times that follow the marks of a day's sessions: lift starts, expected ends and the starts moved by a late running
// session before (DOMAIN.md § Schedule). Worked out from the lifts left when read, and never stored.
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
        DateOnly today) =>
        MovedOf(Forecast(sessions, groups, timetable, disciplines, lifters, attempts, actions, today));

    // By session id, for the sessions with a start from today on. Only today's follow the marks and move; later days
    // show the plan.
    internal static IReadOnlyDictionary<int, SessionForecast> Forecast(
        IReadOnlyList<LiftingSession> sessions,
        IReadOnlyList<LiftingGroup> groups,
        MeetTimetable timetable,
        IReadOnlyList<Discipline> disciplines,
        IReadOnlyList<OrderLifter> lifters,
        IReadOnlyList<OrderAttempt> attempts,
        OrderActions actions,
        DateOnly today)
    {
        Dictionary<int, SessionForecast> forecasts = [];
        SessionTimes? timesBefore = null;
        SessionEnd? endBefore = null;

        foreach (LiftingSession session in sessions.Where(s => s.Day >= today).OrderBy(s => s.Number))
        {
            bool isToday = session.Day == today;

            if (timetable.For(session) is not SessionTimes times)
            {
                timesBefore = null;
                endBefore = null;
                continue;
            }

            MovedStart? late = isToday && timesBefore is not null && endBefore is not null
                ? Move(times.StartsAt, timesBefore.ExpectedEnd, endBefore)
                : null;
            List<LiftingGroup> inSession = [.. groups.Where(g => g.LiftingSessionId == session.LiftingSessionId)];
            (forecasts[session.LiftingSessionId], SessionEnd? end) = Of(inSession, times, late);
            timesBefore = isToday ? times : null;
            endBefore = isToday ? end : null;
        }

        return forecasts;

        // The end is null while nothing can move after the session: no lift of it has a judged time and its own start
        // stands, or lifts are done without one, as when results are typed on the results page.
        (SessionForecast Forecast, SessionEnd? End) Of(List<LiftingGroup> session, SessionTimes times, MovedStart? late)
        {
            HashSet<int> groupIds = [.. session.Select(g => g.LiftingGroupId)];
            Dictionary<int, int> groupByLifter = lifters
                .Where(l => groupIds.Contains(l.GroupId))
                .ToDictionary(l => l.ParticipationId, l => l.GroupId);
            List<OrderAttempt> done = [.. attempts.Where(a => groupByLifter.ContainsKey(a.ParticipationId))];
            HashSet<(int GroupId, Discipline Lift)> begun = [
                .. done.Select(a => (groupByLifter[a.ParticipationId], a.Discipline)),
                .. actions.Skips.Where(s => groupByLifter.ContainsKey(s.ParticipationId)).Select(s => (groupByLifter[s.ParticipationId], s.Discipline)),
            ];

            if (done.Max(a => a.JudgedAt) is DateTime newest)
            {
                return FromTheMarks(session, times, late, groupByLifter, done, begun, newest);
            }

            if (done.Count > 0)
            {
                return (new SessionForecast(late, ExpectedEnd: null, new Dictionary<int, IReadOnlyList<MeetScheduleLift>>()), null);
            }

            DateTime expectedEnd = times.ExpectedEnd + (late is null ? TimeSpan.Zero : late.Start - times.StartsAt);

            return (
                new SessionForecast(late, expectedEnd, Planned(session, times, late, begun)),
                late is null ? null : new SessionEnd(expectedEnd, IsEstimate: true));
        }

        // The planned lift starts, moved by as much as the session's start.
        Dictionary<int, IReadOnlyList<MeetScheduleLift>> Planned(
            List<LiftingGroup> session,
            SessionTimes times,
            MovedStart? late,
            HashSet<(int GroupId, Discipline Lift)> begun)
        {
            TimeSpan delay = late is null ? TimeSpan.Zero : late.Start - times.StartsAt;
            List<Discipline> inOrder = [.. disciplines.Order()];
            Dictionary<int, IReadOnlyList<MeetScheduleLift>> planned = [];

            foreach (int groupId in session.Select(g => g.LiftingGroupId))
            {
                if (!times.LiftStarts.TryGetValue(groupId, out IReadOnlyList<DateTime>? starts))
                {
                    continue;
                }

                bool isFirstOnPlatform = !times.EstimatedStarts.ContainsKey(groupId);

                planned[groupId] = [
                    .. inOrder
                        .Select((lift, i) => new MeetScheduleLift(
                            lift,
                            starts[i] + delay,
                            i > 0 || !isFirstOnPlatform || late is { IsEstimate: true }))
                        .Where(l => !begun.Contains((groupId, l.Lift))),
                ];
            }

            return planned;
        }

        (SessionForecast Forecast, SessionEnd End) FromTheMarks(
            List<LiftingGroup> session,
            SessionTimes times,
            MovedStart? late,
            Dictionary<int, int> groupByLifter,
            List<OrderAttempt> done,
            HashSet<(int GroupId, Discipline Lift)> begun,
            DateTime newest)
        {
            DateTime start = late?.Start ?? times.StartsAt;
            DateTime latest = DateTime.MinValue;
            bool hasLiftsLeft = false;
            Dictionary<int, IReadOnlyList<MeetScheduleLift>> liftStarts = [];

            foreach (IGrouping<int, LiftingGroup> onPlatform in session.GroupBy(g => g.PlatformId))
            {
                List<int> platformGroups = [.. onPlatform.OrderBy(g => g.Number).Select(g => g.LiftingGroupId)];
                DateTime? mark = done
                    .Where(a => platformGroups.Contains(groupByLifter[a.ParticipationId]))
                    .Max(a => a.JudgedAt);
                DateTime from = mark ?? start;
                (TimeSpan left, List<(int GroupId, Discipline Lift, TimeSpan After)> toBegin) = TimeLeft(platformGroups, begun);

                for (int i = 0; i < toBegin.Count; i++)
                {
                    (int groupId, Discipline lift, TimeSpan after) = toBegin[i];

                    // Without a mark the platform's first lift is the session's start, shown as it is.
                    MeetScheduleLift next = mark is null && after == TimeSpan.Zero && lift == disciplines.Min()
                        ? new MeetScheduleLift(lift, start, late?.IsEstimate ?? false)
                        : new MeetScheduleLift(lift, RoundUp(from + after, EstimateStep), IsEstimate: true);

                    liftStarts[groupId] = [.. liftStarts.GetValueOrDefault(groupId, []), next];
                }

                DateTime end = RoundUp(from + left, EstimateStep);
                latest = end > latest ? end : latest;
                hasLiftsLeft |= left > TimeSpan.Zero;
            }

            SessionEnd sessionEnd = hasLiftsLeft
                ? new SessionEnd(latest, IsEstimate: true)
                : new SessionEnd(RoundUp(newest, FinalStep), IsEstimate: false);

            return (new SessionForecast(late, hasLiftsLeft ? latest : null, liftStarts), sessionEnd);
        }

        // Each unfinished lift of each group takes the share of its time that is left, and a lift not yet begun on the
        // platform its break. ToBegin holds the lifts the groups have yet to begin, each with the time left before it.
        (TimeSpan Left, List<(int GroupId, Discipline Lift, TimeSpan After)> ToBegin) TimeLeft(
            List<int> platformGroups,
            HashSet<(int GroupId, Discipline Lift)> begun)
        {
            Dictionary<int, int> competing = lifters
                .Where(l => platformGroups.Contains(l.GroupId) && !actions.Withdrawn.Contains(l.ParticipationId))
                .CountBy(l => l.GroupId)
                .ToDictionary();
            TimeSpan breakBetweenLifts = SessionTimeline.BreakBetweenLifts(competing.Count);
            TimeSpan left = TimeSpan.Zero;
            Discipline first = disciplines.Min();
            List<(int GroupId, Discipline Lift, TimeSpan After)> toBegin = [];

            foreach (Discipline lift in disciplines.Order())
            {
                List<(int GroupId, TimeSpan Share)> shares = [
                    .. platformGroups
                        .Where(competing.ContainsKey)
                        .Select(group => (group, TimeSpan.FromTicks(
                            GroupDurationEstimate.ForOneLift(competing[group], disciplines.Count).Ticks
                            * GroupProgress.LiftsLeft(group, lift, lifters, attempts, actions)
                            / (competing[group] * GroupDurationEstimate.Rounds))))
                        .Where(s => s.Item2 > TimeSpan.Zero),
                ];

                if (shares.Count == 0)
                {
                    continue;
                }

                if (lift != first && !platformGroups.Any(group => begun.Contains((group, lift))))
                {
                    left += breakBetweenLifts;
                }

                foreach ((int group, TimeSpan share) in shares)
                {
                    if (!begun.Contains((group, lift)))
                    {
                        toBegin.Add((group, lift, left));
                    }

                    left += share;
                }
            }

            return (left, toBegin);
        }
    }

    // As Calculate, with the lifters, attempts and table actions of the whole meet.
    internal static async Task<IReadOnlyDictionary<int, MovedStart>> LoadMovedStartsAsync(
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

        return MovedOf(await LoadAsync(dbContext, meetId, sessions, groups, timetable, disciplines, today, cancellationToken));
    }

    // As Forecast, with the lifters, attempts and table actions of the whole meet, read only while a session is today.
    internal static async Task<IReadOnlyDictionary<int, SessionForecast>> LoadAsync(
        ResultsDbContext dbContext,
        int meetId,
        IReadOnlyList<LiftingSession> sessions,
        IReadOnlyList<LiftingGroup> groups,
        MeetTimetable timetable,
        IReadOnlyList<Discipline> disciplines,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        if (!sessions.Any(s => s.Day == today))
        {
            return Forecast(sessions, groups, timetable, disciplines, [], [], OrderActions.None, today);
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

        return Forecast(
            sessions,
            groups,
            timetable,
            disciplines,
            [.. participations.Select(p => new OrderLifter(p.ParticipationId, p.LiftingGroupId!.Value, p.LotNo, string.Empty))],
            [.. participations.SelectMany(p => p.Attempts).Select(a => new OrderAttempt(a.ParticipationId, a.Discipline, a.Round, a.Weight, a.Good, a.JudgedAt))],
            OrderActions.Of(actions, extras: []),
            today);
    }

    private static Dictionary<int, MovedStart> MovedOf(IReadOnlyDictionary<int, SessionForecast> forecasts) =>
        forecasts
            .Where(f => f.Value.MovedStart is not null)
            .ToDictionary(f => f.Key, f => f.Value.MovedStart!);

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
