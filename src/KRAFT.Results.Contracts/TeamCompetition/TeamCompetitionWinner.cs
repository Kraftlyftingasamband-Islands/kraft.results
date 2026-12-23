namespace KRAFT.Results.Contracts.TeamCompetition;

public sealed record class TeamCompetitionWinner(
    string TeamName,
    string TeamTitleShort,
    string? TeamSlug,
    string? LogoImageFilename);
