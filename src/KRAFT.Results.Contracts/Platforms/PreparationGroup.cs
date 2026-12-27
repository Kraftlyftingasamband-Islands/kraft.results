namespace KRAFT.Results.Contracts.Platforms;

// Lifters are in class order, then by lot number.
public sealed record class PreparationGroup(
    int GroupId,
    int Number,
    int PlatformId,
    int PlatformNumber,
    DayPart DayPart,
    IReadOnlyList<PreparationLifter> Lifters,
    GroupTimes Times);
