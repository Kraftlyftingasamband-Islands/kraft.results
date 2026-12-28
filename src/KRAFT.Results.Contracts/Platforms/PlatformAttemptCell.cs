namespace KRAFT.Results.Contracts.Platforms;

// Good is null for a weight handed in and not yet judged; Weight is null when none is handed in. Skipped: the table
// left the round without an attempt.
public sealed record class PlatformAttemptCell(short Round, decimal? Weight, bool? Good, bool Skipped = false);
