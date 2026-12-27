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

    internal LivePlatform(LivePlatformKey key, Platform platform, IReadOnlyList<LiftingGroup> groups, IReadOnlyList<Participation> participations)
    {
        Key = key;
        Platform = platform;
        _participations = participations.ToDictionary(p => p.ParticipationId);
        Order = LiftingOrder.Build(
            [.. groups.Select(g => new OrderGroup(g.LiftingGroupId, g.DayPart, g.Number))],
            Disciplines,
            [.. participations.Select(p => new OrderLifter(p.ParticipationId, p.LiftingGroupId!.Value, p.LotNo, NameOf(p)))],
            [.. participations.SelectMany(p => p.Attempts).Select(a => new OrderAttempt(a.ParticipationId, a.Discipline, a.Round, a.Weight, a.Good, a.JudgedAt))],
            [.. participations.SelectMany(p => p.RequestedWeights.Select(r => new OrderRequest(p.ParticipationId, r.Discipline, r.Round, r.Weight)))],
            platform.Locked);
    }

    internal LivePlatformKey Key { get; }

    internal Platform Platform { get; }

    internal PlatformOrder Order { get; }

    internal IReadOnlyList<Discipline> Disciplines => Key.Meet.Category.GetDisciplines();

    internal Participation? Find(int participationId) => _participations.GetValueOrDefault(participationId);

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
            position is null ? [] : Table(position),
            now);
    }

    private static string NameOf(Participation participation) => $"{participation.Athlete.Firstname} {participation.Athlete.Lastname}";

    private static int? Lot(int lotNo) => lotNo > 0 ? lotNo : null;

    private static RackSettings SettingsOf(Participation p) =>
        new(p.SquatRackHeight, p.SquatRackPosition, p.SquatNote, p.BenchRackHeight, p.BenchSafetyHeight, p.BenchBlocksCm, p.BenchNote);

    private static List<PlatformAttemptCell> Cells(Participation participation, Discipline discipline)
    {
        List<PlatformAttemptCell> cells = [];

        for (short round = LiftingOrder.FirstRound; round <= LiftingOrder.LastRound; round++)
        {
            Attempt? attempt = participation.Attempts.FirstOrDefault(a => a.Discipline == discipline && a.Round == round);
            RequestedWeight? requested = participation.RequestedWeights.FirstOrDefault(r => r.Discipline == discipline && r.Round == round);

            cells.Add(attempt is not null
                ? new PlatformAttemptCell(round, attempt.Weight, attempt.Good)
                : new PlatformAttemptCell(round, requested?.Weight, null));
        }

        return cells;
    }

    private PlatformLifter ToLifter(RoundEntry entry) =>
        new(entry.Lifter.ParticipationId, entry.Lifter.Name, Lot(entry.Lifter.LotNo), entry.Weight, entry.IsGiven, SettingsOf(_participations[entry.Lifter.ParticipationId]));

    private List<PlatformTableRow> Table(OrderPosition position) =>
        _participations.Values
            .Where(p => p.LiftingGroupId == position.Group.GroupId)
            .OrderBy(p => p.LotNo > 0 ? 0 : 1)
            .ThenBy(p => p.LotNo)
            .ThenBy(p => p.ParticipationId)
            .Select(p => new PlatformTableRow(p.ParticipationId, Lot(p.LotNo), NameOf(p), Cells(p, position.Discipline), SettingsOf(p)))
            .ToList();
}
