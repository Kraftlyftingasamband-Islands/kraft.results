using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// The lifting order of a platform (DOMAIN.md § Lifting order), worked out from its groups, lifters, judged attempts and
// requested weights alone, so every rule is reachable without a database. Sessions run in order; within a session each lift
// is done by one group after another, and each group does its three rounds before the next group starts
// (docs/ipf-technical-rules-2026.md § 6.1 (d), (p)).
internal static class LiftingOrder
{
    internal const short FirstRound = 1;
    internal const short LastRound = 3;

    private const decimal Step = 2.5m;

    internal static PlatformOrder Build(
        IReadOnlyList<OrderGroup> groups,
        IReadOnlyList<Discipline> disciplines,
        IReadOnlyList<OrderLifter> lifters,
        IReadOnlyList<OrderAttempt> attempts,
        IReadOnlyList<OrderRequest> requests,
        LiftSlot? locked,
        OrderActions? actions = null)
    {
        actions ??= OrderActions.None;
        Dictionary<int, List<OrderLifter>> byGroup = lifters
            .GroupBy(l => l.GroupId)
            .ToDictionary(g => g.Key, g => g.ToList());
        Dictionary<(int, Discipline, short), OrderAttempt> attemptBySlot = attempts
            .GroupBy(a => (a.ParticipationId, a.Discipline, a.Round))
            .ToDictionary(g => g.Key, g => g.First());
        Dictionary<(int, Discipline, short), decimal> requestBySlot = requests
            .GroupBy(r => (r.ParticipationId, r.Discipline, r.Round))
            .ToDictionary(g => g.Key, g => g.First().Weight);

        Dictionary<(int, Discipline, short), OrderSkip> skipBySlot = actions.Skips
            .GroupBy(k => (k.ParticipationId, k.Discipline, k.Round))
            .ToDictionary(g => g.Key, g => g.First());

        LiftingRecords records = new(attemptBySlot, requestBySlot, skipBySlot, actions.Withdrawn);

        foreach (IGrouping<int, OrderGroup> session in groups.OrderBy(g => g.SessionNumber).ThenBy(g => g.Number).GroupBy(g => g.SessionNumber))
        {
            foreach (Discipline discipline in disciplines.Order())
            {
                foreach (OrderGroup group in session)
                {
                    if (!byGroup.TryGetValue(group.GroupId, out List<OrderLifter>? members))
                    {
                        continue;
                    }

                    for (short round = FirstRound; round <= LastRound; round++)
                    {
                        List<OrderLifter> due = [.. members.Where(l => records.IsDue(l.ParticipationId, discipline, round))];

                        if (due.Count > 0)
                        {
                            return Position(new OrderPosition(group, discipline, round), members, due, records, locked, actions.Extras);
                        }
                    }
                }
            }
        }

        return PlatformOrder.Finished;
    }

    // IPF gives a lifter who hands in no weight 2.5 kg more after a good lift, raised to the next multiple of 2.5 kg, or
    // the same weight after a failed one (docs/ipf-technical-rules-2026.md § 6.1 (k)).
    internal static decimal GivenWeight(decimal lastWeight, bool lastGood) =>
        lastGood ? Math.Ceiling((lastWeight + Step) / Step) * Step : lastWeight;

    private static PlatformOrder Position(
        OrderPosition position,
        List<OrderLifter> members,
        List<OrderLifter> due,
        LiftingRecords records,
        LiftSlot? locked,
        IReadOnlyList<OrderExtra> extras)
    {
        List<RoundEntry> round = [];
        List<OrderLifter> missingOpeners = [];

        foreach (OrderLifter lifter in due)
        {
            if (records.WeightFor(lifter.ParticipationId, position.Discipline, position.Round) is (decimal weight, bool isGiven))
            {
                round.Add(new RoundEntry(lifter, weight, isGiven));
            }
            else
            {
                missingOpeners.Add(lifter);
            }
        }

        // Lowest weight first, then lowest lot number; a lifter without a lot number comes after those with one
        // (docs/ipf-technical-rules-2026.md § 6.1 (g)).
        List<RoundEntry> sorted = round
            .OrderBy(e => e.Weight)
            .ThenBy(e => e.Lifter.LotNo > 0 ? 0 : 1)
            .ThenBy(e => e.Lifter.LotNo)
            .ThenBy(e => e.Lifter.ParticipationId)
            .ToList();

        // An extra attempt follows after everyone else due in the round, or at once for a record attempt and the third
        // deadlift or single-lift bench press (docs/ipf-technical-rules-2026.md § 6.1 (i)).
        Dictionary<int, OrderExtra> extraByLifter = extras
            .Where(x => x.Discipline == position.Discipline && x.Round == position.Round)
            .GroupBy(x => x.ParticipationId)
            .ToDictionary(g => g.Key, g => g.First());
        sorted = [
            .. sorted.Where(e => extraByLifter.TryGetValue(e.Lifter.ParticipationId, out OrderExtra? x) && x.AtOnce),
            .. sorted.Where(e => !extraByLifter.ContainsKey(e.Lifter.ParticipationId)),
            .. sorted.Where(e => extraByLifter.TryGetValue(e.Lifter.ParticipationId, out OrderExtra? x) && !x.AtOnce),
        ];

        // From "Stöng tilbúin" until the lift is marked the current lifter stays, whatever weight is typed.
        if (locked is not null
            && locked.Discipline == position.Discipline
            && locked.Round == position.Round
            && sorted.FindIndex(e => e.Lifter.ParticipationId == locked.ParticipationId) is int index and > 0)
        {
            RoundEntry current = sorted[index];
            sorted.RemoveAt(index);
            sorted.Insert(0, current);
        }

        return new PlatformOrder(
            position,
            sorted,
            [.. missingOpeners.OrderBy(l => l.LotNo > 0 ? 0 : 1).ThenBy(l => l.LotNo).ThenBy(l => l.ParticipationId)],
            NextRound(position, members, records),
            [.. PendingWeights(position, members, records).Where(p => p.Round != position.Round || !missingOpeners.Contains(p.Lifter))]);
    }

    // The weights handed in for the next round by those who have lifted or skipped this one; null while missing.
    private static List<NextRoundEntry> NextRound(OrderPosition position, List<OrderLifter> members, LiftingRecords records)
    {
        if (position.Round == LastRound)
        {
            return [];
        }

        short next = (short)(position.Round + 1);

        return members
            .Where(l => records.IsDone(l.ParticipationId, position.Discipline, position.Round) && !records.IsWithdrawn(l.ParticipationId))
            .Select(l => new NextRoundEntry(l, records.Request(l.ParticipationId, position.Discipline, next)))
            .OrderBy(e => e.Weight is null ? 1 : 0)
            .ThenBy(e => e.Weight)
            .ThenBy(e => e.Lifter.LotNo > 0 ? 0 : 1)
            .ThenBy(e => e.Lifter.LotNo)
            .ToList();
    }

    // Lifters marked or skipped at the table in round 1 or 2 of this lift whose next weight is not saved yet, oldest
    // first.
    private static List<PendingWeight> PendingWeights(OrderPosition position, List<OrderLifter> members, LiftingRecords records)
    {
        List<PendingWeight> pending = [];

        foreach (OrderLifter lifter in members.Where(l => !records.IsWithdrawn(l.ParticipationId)))
        {
            for (short round = LastRound; round >= FirstRound; round--)
            {
                if (!records.IsDone(lifter.ParticipationId, position.Discipline, round))
                {
                    continue;
                }

                short next = (short)(round + 1);

                if (round < LastRound
                    && records.Attempt(lifter.ParticipationId, position.Discipline, next) is null
                    && records.Request(lifter.ParticipationId, position.Discipline, next) is null
                    && records.Owed(lifter, position.Discipline, round) is PendingWeight owed)
                {
                    pending.Add(owed);
                }

                break;
            }
        }

        return [.. pending.OrderBy(p => p.MarkedAt).ThenBy(p => p.Lifter.ParticipationId)];
    }

    private sealed class LiftingRecords(
        Dictionary<(int, Discipline, short), OrderAttempt> attempts,
        Dictionary<(int, Discipline, short), decimal> requests,
        Dictionary<(int, Discipline, short), OrderSkip> skips,
        IReadOnlySet<int> withdrawn)
    {
        internal bool IsWithdrawn(int participationId) => withdrawn.Contains(participationId);

        internal OrderAttempt? Attempt(int participationId, Discipline discipline, short round) =>
            attempts.GetValueOrDefault((participationId, discipline, round));

        internal decimal? Request(int participationId, Discipline discipline, short round) =>
            requests.TryGetValue((participationId, discipline, round), out decimal weight) ? weight : null;

        // A lifter is due in a round once the round before it is marked or skipped; a lifter with three failed attempts
        // in a lift still lifts the later lifts, and a withdrawn lifter lifts no more.
        internal bool IsDue(int participationId, Discipline discipline, short round) =>
            !withdrawn.Contains(participationId)
            && !IsDone(participationId, discipline, round)
            && (round == FirstRound || IsDone(participationId, discipline, (short)(round - 1)));

        // A skipped round counts as a failed lift at its weight for the weight IPF gives next.
        internal OrderAttempt? Last(int participationId, Discipline discipline, short round)
        {
            if (Attempt(participationId, discipline, round) is OrderAttempt attempt)
            {
                return attempt;
            }

            return skips.TryGetValue((participationId, discipline, round), out OrderSkip? skip) && skip.Weight is decimal weight
                ? new OrderAttempt(participationId, discipline, round, weight, Good: false, JudgedAt: null)
                : null;
        }

        // The next weight owed after a finished round. The attempt counts over a skip, and one without a time of
        // judging was not marked at the table, so nothing is owed for it.
        internal PendingWeight? Owed(OrderLifter lifter, Discipline discipline, short round)
        {
            short next = (short)(round + 1);

            if (Attempt(lifter.ParticipationId, discipline, round) is OrderAttempt attempt)
            {
                return attempt.JudgedAt is DateTime judgedAt
                    ? new PendingWeight(lifter, discipline, next, attempt.Weight, attempt.Good, GivenWeight(attempt.Weight, attempt.Good), judgedAt)
                    : null;
            }

            // The given weight after a skip is the skipped one, as after a failed lift.
            return skips.TryGetValue((lifter.ParticipationId, discipline, round), out OrderSkip? skip)
                ? new PendingWeight(lifter, discipline, next, skip.Weight, LastGood: null, skip.Weight, skip.SkippedAt)
                : null;
        }

        internal (decimal Weight, bool IsGiven)? WeightFor(int participationId, Discipline discipline, short round)
        {
            if (Request(participationId, discipline, round) is decimal requested)
            {
                return (requested, false);
            }

            if (round == FirstRound || Last(participationId, discipline, (short)(round - 1)) is not OrderAttempt last)
            {
                return null;
            }

            return (GivenWeight(last.Weight, last.Good), true);
        }

        internal bool IsDone(int participationId, Discipline discipline, short round) =>
            Attempt(participationId, discipline, round) is not null || skips.ContainsKey((participationId, discipline, round));
    }
}
