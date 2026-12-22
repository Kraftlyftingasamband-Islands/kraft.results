namespace KRAFT.Results.Contracts.Clubs;

public sealed record class ClubSeasonMeet(
    int MeetId,
    string Slug,
    string Title,
    DateOnly StartDate,
    bool IsPowerlifting,
    int GoldCount,
    int SilverCount,
    int BronzeCount,
    IReadOnlyList<ClubSeasonResult> Results)
{
    public int AthleteCount => Results.Count;
}
