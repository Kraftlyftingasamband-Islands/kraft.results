namespace KRAFT.Results.Contracts.Rankings;

/// <param name="Rank">The lifter's rank in the list, so the dot and its row can be matched.</param>
public sealed record class RankingMapDot(
    int Rank,
    string Athlete,
    string AthleteSlug,
    decimal Result,
    decimal BodyWeight,
    decimal IpfPoints);
