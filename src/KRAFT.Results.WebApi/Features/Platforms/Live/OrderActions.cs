namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// The table's actions the order reads besides attempts and requested weights (DOMAIN.md § Lifting order): rounds
// skipped, lifters withdrawn, and extra attempts not yet lifted.
internal sealed record class OrderActions(IReadOnlyList<OrderSkip> Skips, IReadOnlyList<OrderExtra> Extras, IReadOnlySet<int> Withdrawn)
{
    internal static OrderActions None { get; } = new([], [], new HashSet<int>());
}
