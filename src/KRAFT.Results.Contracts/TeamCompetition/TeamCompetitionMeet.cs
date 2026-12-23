namespace KRAFT.Results.Contracts.TeamCompetition;

public sealed record class TeamCompetitionMeet(
    string Slug,
    string Title,
    DateOnly StartDate,
    bool IsSelectable,
    int PointsGiven);
