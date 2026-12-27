namespace KRAFT.Results.Contracts.Platforms;

public sealed record class ChangeGroupCommand(int PlatformId, DayPart DayPart);
