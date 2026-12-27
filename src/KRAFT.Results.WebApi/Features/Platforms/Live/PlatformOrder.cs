namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// Position is null once every lift of every group on the platform is marked. Round holds the lifters of the current
// round with a weight, the current lifter first.
internal sealed record class PlatformOrder(
    OrderPosition? Position,
    IReadOnlyList<RoundEntry> Round,
    IReadOnlyList<OrderLifter> MissingOpeners,
    IReadOnlyList<NextRoundEntry> NextRound,
    IReadOnlyList<PendingWeight> PendingWeights)
{
    internal static PlatformOrder Finished { get; } = new(null, [], [], [], []);

    internal RoundEntry? Current => Round.Count > 0 ? Round[0] : null;

    internal LiftSlot? CurrentSlot => Current is RoundEntry current && Position is OrderPosition position ? current.Slot(position) : null;
}
