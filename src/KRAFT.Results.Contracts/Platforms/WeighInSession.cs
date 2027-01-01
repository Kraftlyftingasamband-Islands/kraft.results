namespace KRAFT.Results.Contracts.Platforms;

// A session ("mótshluti") with its announced times in Icelandic time, which is UTC all year (DOMAIN.md § Schedule). The
// times are null together while the session has no weigh-in start, typed or suggested. GroupIds are in group order.
public sealed record class WeighInSession(
    int Number,
    DateOnly Day,
    DateTime? WeighInFrom,
    DateTime? WeighInTo,
    DateTime? StartsAt,
    IReadOnlyList<int> GroupIds);
