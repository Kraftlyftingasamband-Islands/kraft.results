namespace KRAFT.Results.Contracts.TeamCompetition;

public sealed record class TeamCompetitionYear(
    int Year,
    bool IsFinal,
    IReadOnlyList<TeamCompetitionWinner> Women,
    IReadOnlyList<TeamCompetitionWinner> Men,
    IReadOnlyList<TeamCompetitionWinner> Combined);
