namespace KRAFT.Results.Contracts.TeamCompetition;

// MeetPoints are the club's counted points at the snapshot's meet, highest first; empty when it scored none there.
public sealed record class TeamCompetitionSnapshotStanding(
    int Rank,
    string TeamName,
    string TeamTitleShort,
    string TeamSlug,
    string? LogoImageFilename,
    int TotalPoints,
    IReadOnlyList<int> MeetPoints);
