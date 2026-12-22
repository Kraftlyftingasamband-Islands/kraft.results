namespace KRAFT.Results.Contracts.Rankings;

public sealed record class RankingEntry(
    int Rank,
    string Athlete,
    string AthleteSlug,
    string? ProfileImageFilename,
    string? Club,
    int? BirthYear,
    decimal Result,
    decimal? BodyWeight,
    decimal? IpfPoints,
    bool IsClassic,
    string MeetSlug,
    string MeetTitle,
    DateOnly MeetDate);
