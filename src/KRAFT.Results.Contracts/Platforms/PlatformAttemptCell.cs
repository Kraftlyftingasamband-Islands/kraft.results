namespace KRAFT.Results.Contracts.Platforms;

// Good is null for a weight handed in and not yet judged; Weight is null when none is handed in.
public sealed record class PlatformAttemptCell(short Round, decimal? Weight, bool? Good);
