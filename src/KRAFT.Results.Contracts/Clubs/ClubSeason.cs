namespace KRAFT.Results.Contracts.Clubs;

public sealed record class ClubSeason(
    int Year,
    int AthleteCount,
    int MeetCount,
    int Gold,
    int Silver,
    int Bronze,
    IReadOnlyList<ClubSeasonStanding> Standings,
    IReadOnlyList<ClubSeasonTopLifter> TopWomen,
    IReadOnlyList<ClubSeasonTopLifter> TopMen,
    IReadOnlyList<ClubSeasonMeet> Meets);
