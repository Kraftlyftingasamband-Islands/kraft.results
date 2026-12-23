using KRAFT.Results.Contracts.TeamCompetition;

namespace KRAFT.Results.Web.Client.Features.TeamCompetition.Components.Race;

// Move is the rank gained since the previous selectable meet: positive up, negative down, 0 none or new.
public sealed record class TeamRaceRow(
    TeamCompetitionSnapshotStanding Standing,
    int Move,
    IReadOnlyList<TeamRaceSegment> Segments);
