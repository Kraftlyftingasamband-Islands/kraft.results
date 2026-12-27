namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// AtOnce: the repeat follows at once instead of at the end of the round (docs/ipf-technical-rules-2026.md § 6.1 (i)).
internal sealed record class ExtraAttemptValue(bool AtOnce);
