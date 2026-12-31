namespace KRAFT.Results.Contracts.Platforms;

// Lifters are in lot order, then lifters without a lot by name.
public sealed record class WeighInGroup(int GroupId, int Number, int PlatformNumber, IReadOnlyList<WeighInLifter> Lifters);
