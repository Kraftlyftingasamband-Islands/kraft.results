namespace KRAFT.Results.Contracts.Clubs;

public sealed record class ClubSeasonStanding(string Division, int Rank, int RankedClubCount, int Points)
{
    public const string Women = "f";
    public const string Men = "m";
    public const string Combined = "combined";
}
