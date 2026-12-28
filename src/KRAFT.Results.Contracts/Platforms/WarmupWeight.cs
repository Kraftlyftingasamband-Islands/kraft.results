namespace KRAFT.Results.Contracts.Platforms;

// Weight is null while the lifter owes one. OwedSince is the mark the next-weight minute runs from, when there is one.
public sealed record class WarmupWeight(string Name, decimal? Weight, DateTime? OwedSince);
