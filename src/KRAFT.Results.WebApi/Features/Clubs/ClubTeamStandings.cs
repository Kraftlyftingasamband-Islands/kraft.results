using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.TeamCompetition;

using static KRAFT.Results.WebApi.Features.TeamCompetition.TeamStandingsBuilder;

namespace KRAFT.Results.WebApi.Features.Clubs;

internal static class ClubTeamStandings
{
    // The club's place in each team competition table of the year, built from every club's rows
    // exactly as GET /team-competition/{year} builds them, so ranks and points match that page.
    internal static List<ClubSeasonStanding> For(string clubSlug, int year, IReadOnlyCollection<TeamPointRow> rows)
    {
        TeamStandingsTables tables = BuildTables(year, rows);

        (string Division, List<TeamCompetitionStanding> Table)[] divisions = tables.IsGenderSplit
            ? [(ClubSeasonStanding.Women, tables.Women), (ClubSeasonStanding.Men, tables.Men)]
            : [(ClubSeasonStanding.Combined, tables.Combined)];

        List<ClubSeasonStanding> standings = [];

        foreach ((string division, List<TeamCompetitionStanding> table) in divisions)
        {
            TeamCompetitionStanding? club = table.Find(s => s.TeamSlug == clubSlug);

            if (club is not null)
            {
                standings.Add(new ClubSeasonStanding(division, club.Rank, table.Count, club.TotalPoints));
            }
        }

        return standings;
    }
}
