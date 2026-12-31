namespace KRAFT.Results.Contracts.Platforms;

// The three rounds of one lift.
public sealed record class PlatformSessionLift(Discipline Discipline, IReadOnlyList<PlatformAttemptCell> Attempts);
