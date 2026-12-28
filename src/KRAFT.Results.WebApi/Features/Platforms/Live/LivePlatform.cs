using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// A platform with its groups and lifters, and the order worked out from them.
internal sealed class LivePlatform
{
    private readonly Dictionary<int, Participation> _participations;
    private readonly IReadOnlyList<LiftingGroup> _groups;

    internal LivePlatform(
        LivePlatformKey key,
        Platform platform,
        IReadOnlyList<LiftingGroup> groups,
        IReadOnlyList<Participation> participations,
        IReadOnlyList<PlatformAction> actions)
    {
        Key = key;
        Platform = platform;
        _groups = groups;
        _participations = participations.ToDictionary(p => p.ParticipationId);
        Actions = [.. actions.Where(a => !a.IsUndone).OrderBy(a => a.CreatedAt).ThenBy(a => a.PlatformActionId)];
        List<OrderSkip> skips = Actions
            .Where(a => a.Kind == PlatformActionKind.Skip)
            .Select(a => new OrderSkip(a.ParticipationId!.Value, a.Discipline!.Value, a.Round!.Value, a.New<SkipValue>().Weight))
            .ToList();
        List<OrderExtra> extras = Actions
            .Where(a => a.Kind == PlatformActionKind.ExtraAttempt && AttemptAt(a.ParticipationId!.Value, a.Discipline!.Value, a.Round!.Value) is null)
            .Select(a => new OrderExtra(a.ParticipationId!.Value, a.Discipline!.Value, a.Round!.Value, a.New<ExtraAttemptValue>().AtOnce))
            .ToList();
        OrderActions = new OrderActions(
            skips,
            extras,
            Actions.Where(a => a.Kind is PlatformActionKind.Withdraw or PlatformActionKind.Resume)
                .GroupBy(a => a.ParticipationId!.Value)
                .Where(g => g.Last().Kind == PlatformActionKind.Withdraw)
                .Select(g => g.Key)
                .ToHashSet());
        Order = LiftingOrder.Build(
            [.. groups.Select(g => new OrderGroup(g.LiftingGroupId, g.DayPart, g.Number))],
            Disciplines,
            [.. participations.Select(p => new OrderLifter(p.ParticipationId, p.LiftingGroupId!.Value, p.LotNo, NameOf(p)))],
            [.. participations.SelectMany(p => p.Attempts).Select(a => new OrderAttempt(a.ParticipationId, a.Discipline, a.Round, a.Weight, a.Good, a.JudgedAt))],
            [.. participations.SelectMany(p => p.RequestedWeights.Select(r => new OrderRequest(p.ParticipationId, r.Discipline, r.Round, r.Weight)))],
            platform.Locked,
            OrderActions);
    }

    internal LivePlatformKey Key { get; }

    internal Platform Platform { get; }

    internal PlatformOrder Order { get; }

    // The actions of the platform not undone, oldest first.
    internal IReadOnlyList<PlatformAction> Actions { get; }

    internal OrderActions OrderActions { get; }

    internal IReadOnlyList<Discipline> Disciplines => Key.Meet.Category.GetDisciplines();

    internal static RackSettings SettingsOf(Participation p) =>
        new(p.SquatRackHeight, p.SquatRackPosition, p.SquatNote, p.BenchRackHeight, p.BenchSafetyHeight, p.BenchBlocksCm, p.BenchNote);

    internal Participation? Find(int participationId) => _participations.GetValueOrDefault(participationId);

    internal Attempt? AttemptAt(int participationId, Discipline discipline, short round) =>
        Find(participationId)?.Attempts.FirstOrDefault(a => a.Discipline == discipline && a.Round == round);

    internal bool IsWithdrawn(int participationId) => OrderActions.Withdrawn.Contains(participationId);

    internal bool IsSkipped(int participationId, Discipline discipline, short round) =>
        OrderActions.Skips.Any(s => s.ParticipationId == participationId && s.Discipline == discipline && s.Round == round);

    // The newest mark in the current round of the current group's lift: the weight last on the bar.
    internal Attempt? LastOnTheBar(OrderPosition position) =>
        _participations.Values
            .Where(p => p.LiftingGroupId == position.Group.GroupId)
            .SelectMany(p => p.Attempts)
            .Where(a => a.Discipline == position.Discipline && a.Round == position.Round && a.JudgedAt is not null)
            .MaxBy(a => a.JudgedAt);

    // The newest mark anywhere on the platform.
    internal Attempt? LastMark() =>
        _participations.Values
            .SelectMany(p => p.Attempts)
            .Where(a => a.JudgedAt is not null)
            .MaxBy(a => a.JudgedAt);

    // Changes typed at the table to a weight already handed in for the round.
    internal int ChangesOf(LiftSlot slot) =>
        Actions.Count(a => a.Kind == PlatformActionKind.Weight
            && a.ParticipationId == slot.ParticipationId
            && a.Discipline == slot.Discipline
            && a.Round == slot.Round
            && a.Old<WeightValue>().Weight is decimal old
            && old != a.New<WeightValue>().Weight);

    // An opener may be changed until three minutes before a part's first group starts its first lift; for its later
    // lifts, until three minutes before the break after the previous lift ends; for any other group, until the group
    // before it has three lifts or fewer left in that lift (docs/ipf-technical-rules-2026.md § 6.1 (j), DOMAIN.md § Rule
    // warnings).
    internal bool IsOpenerLate(Participation participation, Discipline discipline, DateTime now)
    {
        LiftingGroup group = _groups.First(g => g.LiftingGroupId == participation.LiftingGroupId);
        List<LiftingGroup> part = [.. _groups.Where(g => g.DayPart == group.DayPart).OrderBy(g => g.Number)];
        List<Discipline> lifts = [.. Disciplines.Order()];
        int index = part.IndexOf(group);
        int liftIndex = lifts.IndexOf(discipline);
        TimeSpan threeMinutes = TimeSpan.FromMinutes(3);

        if (index > 0)
        {
            return LiftsLeft(part[index - 1], discipline) <= 3;
        }

        if (liftIndex <= 0)
        {
            return group.StartsAt is DateTime startsAt && now > startsAt - threeMinutes;
        }

        Discipline previous = lifts[liftIndex - 1];

        if (part.Any(g => LiftsLeft(g, previous) > 0))
        {
            return false;
        }

        DateTime? lastMark = _participations.Values
            .Where(p => part.Any(g => g.LiftingGroupId == p.LiftingGroupId))
            .SelectMany(p => p.Attempts)
            .Where(a => a.Discipline == previous)
            .Max(a => a.JudgedAt);
        TimeSpan pause = TimeSpan.FromMinutes(part.Count == 1 ? 20 : 10);

        return lastMark is DateTime last && now > last + pause - threeMinutes;
    }

    // The press must name the current lifter, lift and round, so two screens cannot act on the same lift twice.
    internal Result<RoundEntry> Current(int participationId, Discipline discipline, short round)
    {
        if (Order.CurrentSlot != new LiftSlot(participationId, discipline, round))
        {
            return LivePlatformErrors.NotCurrent;
        }

        return Order.Current!;
    }

    internal PlatformState ToState(DateTime now)
    {
        OrderPosition? position = Order.Position;
        AttemptClock? clock = Platform.Locked is LiftSlot locked && locked == Order.CurrentSlot && Platform.BarReadyAt is DateTime startedAt
            ? new AttemptClock(startedAt, Platform.LiftStartedAt)
            : null;

        return new PlatformState(
            Key.Meet.Slug,
            Key.Meet.Title,
            Platform.Number,
            position is null ? null : new PlatformPosition(position.Group.Number, position.Group.DayPart, position.Discipline, position.Round),
            Order.Current is RoundEntry current ? ToLifter(current) : null,
            clock,
            [.. Order.Round.Skip(1).Select(ToLifter)],
            [.. Order.NextRound.Select(e => new NextRoundWeight(e.Lifter.ParticipationId, e.Lifter.Name, e.Weight))],
            [.. Order.MissingOpeners.Select(l => new MissingOpener(l.ParticipationId, l.Name))],
            [.. Order.PendingWeights.Select(p => new PendingNextWeight(p.Lifter.ParticipationId, p.Lifter.Name, p.Discipline, p.Round, p.Last.Weight, p.Last.Good, p.GivenWeight, p.MarkedAt))],
            position is null ? [] : Rows(position.Group.GroupId, position.Discipline),
            OtherGroups(position),
            Disciplines,
            now);
    }

    private static string NameOf(Participation participation) => $"{participation.Athlete.Firstname} {participation.Athlete.Lastname}";

    private static int? Lot(int lotNo) => lotNo > 0 ? lotNo : null;

    private List<PlatformAttemptCell> Cells(Participation participation, Discipline discipline)
    {
        List<PlatformAttemptCell> cells = [];

        for (short round = LiftingOrder.FirstRound; round <= LiftingOrder.LastRound; round++)
        {
            Attempt? attempt = participation.Attempts.FirstOrDefault(a => a.Discipline == discipline && a.Round == round);
            RequestedWeight? requested = participation.RequestedWeights.FirstOrDefault(r => r.Discipline == discipline && r.Round == round);

            cells.Add(attempt is not null
                ? new PlatformAttemptCell(round, attempt.Weight, attempt.Good)
                : new PlatformAttemptCell(round, requested?.Weight, null, IsSkipped(participation.ParticipationId, discipline, round)));
        }

        return cells;
    }

    private PlatformLifter ToLifter(RoundEntry entry) =>
        new(entry.Lifter.ParticipationId, entry.Lifter.Name, Lot(entry.Lifter.LotNo), entry.Weight, entry.IsGiven, SettingsOf(_participations[entry.Lifter.ParticipationId]));

    private List<PlatformTableRow> Rows(int groupId, Discipline discipline) =>
        _participations.Values
            .Where(p => p.LiftingGroupId == groupId)
            .OrderBy(p => p.LotNo > 0 ? 0 : 1)
            .ThenBy(p => p.LotNo)
            .ThenBy(p => p.ParticipationId)
            .Select(p => new PlatformTableRow(
                p.ParticipationId,
                Lot(p.LotNo),
                NameOf(p),
                Cells(p, discipline),
                SettingsOf(p),
                IsWithdrawn(p.ParticipationId),
                [.. p.Attempts.OrderBy(a => a.Discipline).ThenBy(a => a.Round).Select(a => new PlatformMarkedAttempt(a.Discipline, a.Round, a.Weight, a.Good))]))
            .ToList();

    // Attempts of a group that has moved on, or waits for a later lift, stay correctable ("Breyta").
    private List<PlatformOtherGroup> OtherGroups(OrderPosition? position) =>
        _groups
            .Where(g => g.LiftingGroupId != position?.Group.GroupId)
            .OrderBy(g => g.DayPart)
            .ThenBy(g => g.Number)
            .Select(g => (Group: g, Marked: _participations.Values.Where(p => p.LiftingGroupId == g.LiftingGroupId).SelectMany(p => p.Attempts).ToList()))
            .Where(g => g.Marked.Count > 0)
            .Select(g =>
            {
                Discipline latest = g.Marked.Max(a => a.Discipline);
                return new PlatformOtherGroup(g.Group.Number, g.Group.DayPart, latest, Rows(g.Group.LiftingGroupId, latest));
            })
            .ToList();

    // Rounds of a lift not yet lifted or skipped by the group's lifters still competing.
    private int LiftsLeft(LiftingGroup group, Discipline discipline) =>
        _participations.Values
            .Where(p => p.LiftingGroupId == group.LiftingGroupId && !IsWithdrawn(p.ParticipationId))
            .Sum(p => Enumerable.Range(LiftingOrder.FirstRound, LiftingOrder.LastRound)
                .Count(r => AttemptAt(p.ParticipationId, discipline, (short)r) is null && !IsSkipped(p.ParticipationId, discipline, (short)r)));
}
