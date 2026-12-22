namespace KRAFT.Results.Contracts.Clubs;

public sealed record class ClubSeason(
    int Year,
    IReadOnlyList<ClubSeasonTopLifter> TopWomen,
    IReadOnlyList<ClubSeasonTopLifter> TopMen,
    IReadOnlyList<ClubSeasonMeet> Meets);
