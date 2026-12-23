using KRAFT.Results.Contracts.TeamCompetition;

namespace KRAFT.Results.WebApi.Features.TeamCompetition;

internal static class TeamStandingsBuilder
{
    internal const int GenderSplitStartYear = 2015;
    internal const int BestNThresholdYear = 2012;
    internal const int BestNModern = 5;
    internal const int BestNLegacy = 6;

    internal static int GetBestN(int year) =>
        year >= BestNThresholdYear ? BestNModern : BestNLegacy;

    internal static TeamStandingsTables BuildTables(int year, IReadOnlyCollection<TeamPointRow> rows)
    {
        int bestN = GetBestN(year);
        TableRows tableRows = SplitIntoTables(year, rows);

        return new TeamStandingsTables(
            tableRows.IsGenderSplit,
            BuildStandings(tableRows.Women, bestN),
            BuildStandings(tableRows.Men, bestN),
            BuildStandings(tableRows.Combined, bestN));
    }

    internal static TableRows SplitIntoTables(int year, IReadOnlyCollection<TeamPointRow> rows)
    {
        if (year >= GenderSplitStartYear)
        {
            return new TableRows(
                true,
                rows.Where(r => r.Gender == "f").ToList(),
                rows.Where(r => r.Gender == "m").ToList(),
                []);
        }

        return new TableRows(false, [], [], rows.ToList());
    }

    internal static List<TeamCompetitionStanding> BuildStandings(
        IEnumerable<TeamPointRow> rows, int bestN) =>
        RankTeams(rows, bestN)
            .Select(t => new TeamCompetitionStanding(
                t.Rank,
                t.Team.TeamName,
                t.Team.TeamTitleShort,
                t.Team.TeamSlug,
                t.Team.LogoImageFilename,
                t.Team.TotalPoints))
            .ToList();

    // The points that count at each meet: a club's best N team points there, highest first.
    internal static List<CountedMeetPoints> CountedPoints(IEnumerable<TeamPointRow> rows, int bestN) =>
        rows
            .GroupBy(r => (r.TeamId, r.MeetId))
            .Select(g => new CountedMeetPoints(
                g.Key.TeamId,
                g.Key.MeetId,
                g.Select(r => r.Points)
                    .OrderByDescending(p => p)
                    .Take(bestN)
                    .ToList()))
            .ToList();

    internal static List<RankedTeam> RankTeams(IEnumerable<TeamPointRow> rows, int bestN)
    {
        List<TeamPointRow> rowList = rows.ToList();
        ILookup<int, CountedMeetPoints> countedByTeam = CountedPoints(rowList, bestN).ToLookup(c => c.TeamId);

        List<TeamAggregate> teamAggregates = rowList
            .GroupBy(r => r.TeamId)
            .Select(g =>
            {
                List<int> allBestPoints = countedByTeam[g.Key]
                    .SelectMany(c => c.Points)
                    .ToList();

                int totalPoints = allBestPoints.Sum();

                Dictionary<int, int> tiebreakerCounts = new();
                foreach (int pointValue in TeamPointScale.Values)
                {
                    tiebreakerCounts[pointValue] = allBestPoints.Count(p => p == pointValue);
                }

                TeamPointRow first = g.First();

                return new TeamAggregate(
                    first.TeamId,
                    first.TeamName,
                    first.TeamTitleShort,
                    first.TeamSlug,
                    first.LogoImageFilename,
                    totalPoints,
                    tiebreakerCounts);
            })
            .OrderByDescending(t => t.TotalPoints)
            .ThenByDescending(t => t.TiebreakerCounts.GetValueOrDefault(12))
            .ThenByDescending(t => t.TiebreakerCounts.GetValueOrDefault(9))
            .ThenByDescending(t => t.TiebreakerCounts.GetValueOrDefault(8))
            .ThenByDescending(t => t.TiebreakerCounts.GetValueOrDefault(7))
            .ThenByDescending(t => t.TiebreakerCounts.GetValueOrDefault(6))
            .ThenByDescending(t => t.TiebreakerCounts.GetValueOrDefault(5))
            .ThenByDescending(t => t.TiebreakerCounts.GetValueOrDefault(4))
            .ThenByDescending(t => t.TiebreakerCounts.GetValueOrDefault(3))
            .ThenByDescending(t => t.TiebreakerCounts.GetValueOrDefault(2))
            .ThenByDescending(t => t.TiebreakerCounts.GetValueOrDefault(1))
            .ToList();

        List<RankedTeam> ranked = [];
        int currentRank = 1;

        for (int i = 0; i < teamAggregates.Count; i++)
        {
            TeamAggregate team = teamAggregates[i];

            if (i > 0 && !AreEqual(teamAggregates[i - 1], team))
            {
                currentRank = i + 1;
            }

            ranked.Add(new RankedTeam(currentRank, team));
        }

        return ranked;
    }

    private static bool AreEqual(TeamAggregate a, TeamAggregate b)
    {
        if (a.TotalPoints != b.TotalPoints)
        {
            return false;
        }

        return TeamPointScale.Values.All(pointValue =>
            a.TiebreakerCounts.GetValueOrDefault(pointValue) ==
            b.TiebreakerCounts.GetValueOrDefault(pointValue));
    }

    internal sealed record TeamPointRow(
        int TeamId,
        string TeamName,
        string TeamTitleShort,
        string TeamSlug,
        string? LogoImageFilename,
        string Gender,
        int Year,
        int MeetId,
        int Points);

    internal sealed record TeamStandingsTables(
        bool IsGenderSplit,
        List<TeamCompetitionStanding> Women,
        List<TeamCompetitionStanding> Men,
        List<TeamCompetitionStanding> Combined);

    internal sealed record TableRows(
        bool IsGenderSplit,
        List<TeamPointRow> Women,
        List<TeamPointRow> Men,
        List<TeamPointRow> Combined);

    internal sealed record CountedMeetPoints(int TeamId, int MeetId, List<int> Points);

    internal sealed record RankedTeam(int Rank, TeamAggregate Team);

    internal sealed record TeamAggregate(
        int TeamId,
        string TeamName,
        string TeamTitleShort,
        string TeamSlug,
        string? LogoImageFilename,
        int TotalPoints,
        Dictionary<int, int> TiebreakerCounts);
}
