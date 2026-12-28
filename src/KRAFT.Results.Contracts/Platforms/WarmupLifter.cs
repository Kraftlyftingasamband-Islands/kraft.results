namespace KRAFT.Results.Contracts.Platforms;

// LiftsUntilTurn is 1 for the lifter after the current one.
public sealed record class WarmupLifter(string Name, decimal Weight, int LiftsUntilTurn);
