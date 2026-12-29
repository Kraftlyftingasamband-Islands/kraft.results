using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// How far a group has come in a lift, and which group lifts after it (DOMAIN.md § Displays). Pure, like LiftingOrder, so
// the opener deadline and the warm-up display count by one rule.
internal static class GroupProgress
{
    // Rounds of a lift not yet lifted or skipped by the group's lifters still competing; a lifter without an opener counts.
    internal static int LiftsLeft(int groupId, Discipline discipline, IReadOnlyList<OrderLifter> lifters, IReadOnlyList<OrderAttempt> attempts, OrderActions actions)
    {
        HashSet<(int, short)> done = [
            .. attempts.Where(a => a.Discipline == discipline).Select(a => (a.ParticipationId, a.Round)),
            .. actions.Skips.Where(s => s.Discipline == discipline).Select(s => (s.ParticipationId, s.Round)),
        ];

        return lifters
            .Where(l => l.GroupId == groupId && !actions.Withdrawn.Contains(l.ParticipationId))
            .Sum(l => Enumerable.Range(LiftingOrder.FirstRound, LiftingOrder.LastRound).Count(r => !done.Contains((l.ParticipationId, (short)r))));
    }

    // The group the lifting order reaches once the current group finishes the current lift: the next group of the
    // session in the same lift, else the session's first group in the next lift, else the next session's first group in its
    // first lift. Groups without lifters are passed over, as the order does.
    internal static OrderPosition? NextGroup(IReadOnlyList<OrderGroup> groups, IReadOnlyList<Discipline> disciplines, IReadOnlyList<OrderLifter> lifters, OrderPosition position)
    {
        HashSet<int> withLifters = [.. lifters.Select(l => l.GroupId)];
        List<Discipline> lifts = [.. disciplines.Order()];
        List<(OrderGroup Group, Discipline Discipline)> sequence = [
            .. groups
                .Where(g => withLifters.Contains(g.GroupId))
                .OrderBy(g => g.SessionNumber)
                .ThenBy(g => g.Number)
                .GroupBy(g => g.SessionNumber)
                .SelectMany(session => lifts.SelectMany(lift => session.Select(g => (g, lift)))),
        ];
        int index = sequence.IndexOf((position.Group, position.Discipline));

        return index >= 0 && index + 1 < sequence.Count
            ? new OrderPosition(sequence[index + 1].Group, sequence[index + 1].Discipline, LiftingOrder.FirstRound)
            : null;
    }
}
