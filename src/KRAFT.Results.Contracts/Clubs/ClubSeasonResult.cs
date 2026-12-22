namespace KRAFT.Results.Contracts.Clubs;

public sealed record class ClubSeasonResult(
    int ParticipationId,
    int Rank,
    string Athlete,
    string AthleteSlug,
    string WeightCategory,
    string AgeCategory,
    decimal Total,
    decimal IpfPoints,
    bool Disqualified);
