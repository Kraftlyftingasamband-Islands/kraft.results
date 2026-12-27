namespace KRAFT.Results.Contracts.Platforms;

// Weight is null while the lifter has handed in none.
public sealed record class NextRoundWeight(int ParticipationId, string Name, decimal? Weight);
