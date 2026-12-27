namespace KRAFT.Results.Contracts.Platforms;

// The weight a lifter asks for in the first round of a lift.
public sealed record class Opener(Discipline Discipline, decimal Weight);
