namespace KRAFT.Results.Contracts.TeamCompetition;

// The standings after the meet with MeetSlug (DOMAIN.md § Standings after a meet).
public sealed record class TeamCompetitionSnapshot(
    string MeetSlug,
    IReadOnlyList<TeamCompetitionSnapshotStanding> Women,
    IReadOnlyList<TeamCompetitionSnapshotStanding> Men,
    IReadOnlyList<TeamCompetitionSnapshotStanding> Combined);
