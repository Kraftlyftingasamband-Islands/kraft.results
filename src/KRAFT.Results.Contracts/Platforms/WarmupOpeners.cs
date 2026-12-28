namespace KRAFT.Results.Contracts.Platforms;

// A group's openers for a lift, lightest first, then by lot number; lifters without an opener last.
public sealed record class WarmupOpeners(int GroupNumber, Discipline Discipline, IReadOnlyList<WarmupWeight> Lifters);
