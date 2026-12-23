using KRAFT.Results.Contracts.TeamCompetition;

namespace KRAFT.Results.Web.Client.Features.TeamCompetition.Components.Race;

public sealed record class TeamRaceSegment(
    TeamCompetitionMeet Meet,
    IReadOnlyList<int> Points,
    double WidthPercent,
    bool IsSelected);
