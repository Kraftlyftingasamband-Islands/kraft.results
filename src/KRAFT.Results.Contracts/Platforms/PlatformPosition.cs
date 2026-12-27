namespace KRAFT.Results.Contracts.Platforms;

public sealed record class PlatformPosition(int GroupNumber, DayPart DayPart, Discipline Discipline, short Round);
