namespace KRAFT.Results.Contracts.Platforms;

public sealed record class PlatformPosition(int GroupNumber, int SessionNumber, Discipline Discipline, short Round);
