using KRAFT.Results.Contracts.TeamCompetition;

namespace KRAFT.Results.Web.Client.Features.TeamCompetition.Components.Race;

// One table (women, men or combined) of the team competition as it stood after the selected meet.
public sealed record class TeamRaceTable(
    string LeaderLabel,
    IReadOnlyList<TeamCompetitionSnapshotStanding> Leaders,
    string? LeadText,
    IReadOnlyList<TeamRaceRow> Rows)
{
    public static TeamRaceTable For(
        TeamCompetitionResponse response,
        int selectedIndex,
        Func<TeamCompetitionSnapshot, IReadOnlyList<TeamCompetitionSnapshotStanding>> table)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(table);

        TeamCompetitionSnapshot selected = response.Snapshots[selectedIndex];
        IReadOnlyList<TeamCompetitionSnapshotStanding> standings = table(selected);

        Dictionary<string, int> previousRanks = selectedIndex == 0
            ? []
            : table(response.Snapshots[selectedIndex - 1]).ToDictionary(s => s.TeamSlug, s => s.Rank);

        // Bars share one scale for every selection, so they grow as the season goes on.
        int scale = Math.Max(1, table(response.Snapshots[^1]).Select(s => s.TotalPoints).DefaultIfEmpty(0).Max());

        Dictionary<string, TeamCompetitionMeet> meetsBySlug = response.Meets.ToDictionary(m => m.Slug);
        List<(TeamCompetitionMeet Meet, IReadOnlyList<TeamCompetitionSnapshotStanding> Standings)> snapshotsSoFar = response.Snapshots
            .Take(selectedIndex + 1)
            .Select(s => (meetsBySlug[s.MeetSlug], table(s)))
            .ToList();

        List<TeamRaceRow> rows = standings
            .Select(standing => new TeamRaceRow(
                standing,
                previousRanks.TryGetValue(standing.TeamSlug, out int previousRank) ? previousRank - standing.Rank : 0,
                snapshotsSoFar
                    .Select(s => (s.Meet, Points: s.Standings.FirstOrDefault(o => o.TeamSlug == standing.TeamSlug)?.MeetPoints ?? []))
                    .Where(s => s.Points.Count > 0)
                    .Select(s => new TeamRaceSegment(
                        s.Meet,
                        s.Points,
                        s.Points.Sum() * 100.0 / scale,
                        s.Meet.Slug == selected.MeetSlug))
                    .ToList()))
            .ToList();

        List<TeamCompetitionSnapshotStanding> leaders = standings.Where(s => s.Rank == 1).ToList();

        return new TeamRaceTable(
            LeaderLabelFor(response, selectedIndex),
            leaders,
            LeadTextFor(leaders, standings),
            rows);
    }

    private static string LeaderLabelFor(TeamCompetitionResponse response, int selectedIndex)
    {
        if (response.IsFinal && selectedIndex == response.Snapshots.Count - 1)
        {
            return $"Sigurvegari {response.Year}";
        }

        string selectedSlug = response.Snapshots[selectedIndex].MeetSlug;
        int position = response.Meets.Select(m => m.Slug).ToList().IndexOf(selectedSlug) + 1;
        int meetCount = response.Meets.Count;

        return $"Efst eftir {position} af {meetCount} {(meetCount == 1 ? "móti" : "mótum")}";
    }

    private static string? LeadTextFor(
        List<TeamCompetitionSnapshotStanding> leaders,
        IReadOnlyList<TeamCompetitionSnapshotStanding> standings)
    {
        if (leaders.Count != 1 || standings.Count < 2)
        {
            return null;
        }

        TeamCompetitionSnapshotStanding leader = leaders[0];
        TeamCompetitionSnapshotStanding second = standings[1];
        int lead = leader.TotalPoints - second.TotalPoints;

        if (lead == 0)
        {
            return $"Jafnt {second.TeamName} að stigum";
        }

        string points = lead % 10 == 1 && lead % 100 != 11 ? "stigi" : "stigum";
        return $"{lead} {points} á undan {second.TeamName}";
    }
}
