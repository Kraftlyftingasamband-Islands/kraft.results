using KRAFT.Results.Contracts.TeamCompetition;

using static KRAFT.Results.WebApi.Features.TeamCompetition.TeamStandingsBuilder;

namespace KRAFT.Results.WebApi.Features.TeamCompetition.GetYears;

internal sealed class GetTeamCompetitionYearsHandler(ResultsDbContext dbContext)
{
    // The team competition results kept on this site start with the 2010 season.
    internal const int FirstSeasonYear = 2010;

    public async Task<TeamCompetitionYears> Handle(CancellationToken cancellationToken)
    {
        DateTime today = DateTime.UtcNow.Date;

        List<TeamPointRow> rows = await TeamPointRows.FromYearAsync(dbContext, FirstSeasonYear, cancellationToken);
        ILookup<int, TeamPointRow> rowsByYear = rows.ToLookup(r => r.Year);
        List<int> years = rowsByYear.Select(g => g.Key).Order().ToList();
        HashSet<int> finalYears = await FinalTeamCompetitionSeason.YearsAsync(dbContext, years, today, cancellationToken);

        return new TeamCompetitionYears(years
            .Select(year => finalYears.Contains(year)
                ? FinalYear(year, rowsByYear[year].ToList())
                : new TeamCompetitionYear(year, false, [], [], []))
            .ToList());
    }

    // DOMAIN.md § Final team competition season: every club ranked first, alone or shared, wins.
    private static TeamCompetitionYear FinalYear(int year, List<TeamPointRow> rows)
    {
        TeamStandingsTables tables = BuildTables(year, rows);

        return new TeamCompetitionYear(year, true, Winners(tables.Women), Winners(tables.Men), Winners(tables.Combined));
    }

    private static List<TeamCompetitionWinner> Winners(List<TeamCompetitionStanding> standings) =>
        standings
            .Where(s => s.Rank == 1)
            .Select(s => new TeamCompetitionWinner(s.TeamName, s.TeamTitleShort, s.TeamSlug, s.LogoImageFilename))
            .ToList();
}
