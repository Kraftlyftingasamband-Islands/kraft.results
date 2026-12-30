namespace KRAFT.Results.Contracts.Platforms;

// Lifters are in class order, then by lot number. EstimatedStart is null for the first group with lifters on its platform
// in the session, for an empty group, and while the session has no weigh-in start.
public sealed record class PreparationGroup(
    int GroupId,
    int Number,
    int PlatformId,
    int PlatformNumber,
    DateTime? EstimatedStart,
    IReadOnlyList<PreparationLifter> Lifters);
