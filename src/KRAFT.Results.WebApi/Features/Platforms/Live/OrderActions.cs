using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// The table's actions the order reads besides attempts and requested weights (DOMAIN.md § Lifting order): rounds
// skipped, lifters withdrawn, and extra attempts not yet lifted.
internal sealed record class OrderActions(IReadOnlyList<OrderSkip> Skips, IReadOnlyList<OrderExtra> Extras, IReadOnlySet<int> Withdrawn)
{
    internal static OrderActions None { get; } = new([], [], new HashSet<int>());

    // The actions are those not undone, oldest first: a lifter is withdrawn while the latest of the two says so.
    internal static OrderActions Of(IReadOnlyList<PlatformAction> actions, IReadOnlyList<OrderExtra> extras)
    {
        List<OrderSkip> skips = actions
            .Where(a => a.Kind == PlatformActionKind.Skip)
            .Select(a => new OrderSkip(a.ParticipationId!.Value, a.Discipline!.Value, a.Round!.Value, a.New<SkipValue>().Weight, a.CreatedAt))
            .ToList();
        HashSet<int> withdrawn = actions
            .Where(a => a.Kind is PlatformActionKind.Withdraw or PlatformActionKind.Resume)
            .GroupBy(a => a.ParticipationId!.Value)
            .Where(g => g.Last().Kind == PlatformActionKind.Withdraw)
            .Select(g => g.Key)
            .ToHashSet();

        return new OrderActions(skips, extras, withdrawn);
    }
}
