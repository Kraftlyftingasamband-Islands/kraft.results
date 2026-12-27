namespace KRAFT.Results.Contracts.Platforms;

// The lifter's minute: from "Stöng tilbúin" (StartedAt) until "Lyfta hafin" (StoppedAt).
public sealed record class AttemptClock(DateTime StartedAt, DateTime? StoppedAt);
