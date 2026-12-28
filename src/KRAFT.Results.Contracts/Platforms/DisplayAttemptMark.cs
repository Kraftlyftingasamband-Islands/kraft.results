namespace KRAFT.Results.Contracts.Platforms;

// Good is null for an attempt not judged; IsCurrent marks the one on the bar now.
public sealed record class DisplayAttemptMark(short Round, bool? Good, bool IsCurrent);
