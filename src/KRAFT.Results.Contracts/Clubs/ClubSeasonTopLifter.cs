namespace KRAFT.Results.Contracts.Clubs;

public sealed record class ClubSeasonTopLifter(
    string AthleteSlug,
    string Name,
    string? ProfileImageFilename,
    string WeightCategory,
    decimal Total,
    decimal IpfPoints);
