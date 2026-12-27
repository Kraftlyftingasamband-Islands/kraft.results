namespace KRAFT.Results.Contracts.Platforms;

// IsWeightGiven: no weight was handed in, so the lifter is ordered by the weight IPF gives.
public sealed record class PlatformLifter(int ParticipationId, string Name, int? LotNo, decimal Weight, bool IsWeightGiven, RackSettings Settings);
