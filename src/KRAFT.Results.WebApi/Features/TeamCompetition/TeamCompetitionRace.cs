using KRAFT.Results.Contracts.TeamCompetition;

using static KRAFT.Results.WebApi.Features.TeamCompetition.TeamStandingsBuilder;

namespace KRAFT.Results.WebApi.Features.TeamCompetition;

// DOMAIN.md § Standings after a meet.
internal static class TeamCompetitionRace
{
    // meets are the year's team competition meets in strip order (start date, then meet id).
    internal static TeamCompetitionResponse Build(
        int year,
        bool isFinal,
        IReadOnlyList<RaceMeet> meets,
        IReadOnlyCollection<TeamPointRow> rows)
    {
        int bestN = GetBestN(year);
        TeamStandingsTables final = BuildTables(year, rows);
        TableRows tableRows = SplitIntoTables(year, rows);

        Dictionary<(int TeamId, int MeetId), List<int>> womenCounted = CountedByTeamAndMeet(tableRows.Women, bestN);
        Dictionary<(int TeamId, int MeetId), List<int>> menCounted = CountedByTeamAndMeet(tableRows.Men, bestN);
        Dictionary<(int TeamId, int MeetId), List<int>> combinedCounted = CountedByTeamAndMeet(tableRows.Combined, bestN);

        Dictionary<int, int> positionByMeetId = meets
            .Select((meet, index) => (meet.MeetId, index))
            .ToDictionary(m => m.MeetId, m => m.index);

        List<TeamCompetitionMeet> stripMeets = meets
            .Select(m => new TeamCompetitionMeet(
                m.Slug,
                m.Title,
                m.StartDate,
                m.IsSelectable,
                new[] { womenCounted, menCounted, combinedCounted }
                    .SelectMany(table => table)
                    .Where(c => c.Key.MeetId == m.MeetId)
                    .Sum(c => c.Value.Sum())))
            .ToList();

        List<TeamCompetitionSnapshot> snapshots = meets
            .Select((meet, index) => (meet, index))
            .Where(m => m.meet.IsSelectable)
            .Select(m =>
            {
                List<TeamPointRow> rowsSoFar = rows
                    .Where(r => positionByMeetId.TryGetValue(r.MeetId, out int position) && position <= m.index)
                    .ToList();
                TableRows tablesSoFar = SplitIntoTables(year, rowsSoFar);

                return new TeamCompetitionSnapshot(
                    m.meet.Slug,
                    SnapshotStandings(tablesSoFar.Women, bestN, m.meet.MeetId, womenCounted),
                    SnapshotStandings(tablesSoFar.Men, bestN, m.meet.MeetId, menCounted),
                    SnapshotStandings(tablesSoFar.Combined, bestN, m.meet.MeetId, combinedCounted));
            })
            .ToList();

        return new TeamCompetitionResponse(
            year,
            final.IsGenderSplit,
            final.Women,
            final.Men,
            final.Combined,
            isFinal,
            stripMeets,
            snapshots);
    }

    private static Dictionary<(int TeamId, int MeetId), List<int>> CountedByTeamAndMeet(List<TeamPointRow> rows, int bestN) =>
        CountedPoints(rows, bestN).ToDictionary(c => (c.TeamId, c.MeetId), c => c.Points);

    private static List<TeamCompetitionSnapshotStanding> SnapshotStandings(
        List<TeamPointRow> rows,
        int bestN,
        int meetId,
        Dictionary<(int TeamId, int MeetId), List<int>> counted) =>
        RankTeams(rows, bestN)
            .Select(t => new TeamCompetitionSnapshotStanding(
                t.Rank,
                t.Team.TeamName,
                t.Team.TeamTitleShort,
                t.Team.TeamSlug,
                t.Team.LogoImageFilename,
                t.Team.TotalPoints,
                counted.GetValueOrDefault((t.Team.TeamId, meetId)) ?? []))
            .ToList();
}
