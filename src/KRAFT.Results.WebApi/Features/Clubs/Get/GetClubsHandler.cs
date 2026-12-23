using System.Linq.Expressions;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.TeamCompetition;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

using static KRAFT.Results.WebApi.Features.TeamCompetition.TeamStandingsBuilder;

namespace KRAFT.Results.WebApi.Features.Clubs.Get;

internal sealed class GetClubsHandler
{
    private readonly ResultsDbContext _dbContext;

    public GetClubsHandler(ResultsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // Every club's history in a fixed number of queries, with the same rules as GET /teams/{slug}:
    // member activity (§ Club members and activity), season years and wins (§ Club results and seasons).
    public async Task<List<ClubSummary>> Handle(CancellationToken cancellationToken)
    {
        DateTime today = DateTime.UtcNow.Date;
        int activeFromYear = today.Year - 1;
        Expression<Func<Participation, bool>> competed = Competed.On(today);

        var clubs = await _dbContext.Set<Club>()
            .Where(x => x.Country == Country.Iceland)
            .OrderBy(x => x.Title)
            .Select(x => new
            {
                x.ClubId,
                x.Slug,
                x.Title,
                x.TitleShort,
                x.LogoImageFilename,
            })
            .ToListAsync(cancellationToken);

        List<int> activeMemberClubIds = await _dbContext.Set<Athlete>()
            .WithCurrentClub(DateOnly.FromDateTime(today))
            .Where(x => x.Club != null)
            .Where(x => x.Athlete.Participations
                .AsQueryable()
                .Where(competed)
                .Max(p => (int?)p.Meet.StartDate.Year) >= activeFromYear)
            .Select(x => x.Club!.ClubId)
            .ToListAsync(cancellationToken);

        Dictionary<int, int> activeMemberCounts = activeMemberClubIds
            .GroupBy(id => id)
            .ToDictionary(g => g.Key, g => g.Count());

        var athleteCounts = await _dbContext.Set<Participation>()
            .WhereClubResults(today)
            .GroupBy(p => new { ClubId = p.ClubId!.Value, p.Meet.StartDate.Year })
            .Select(g => new
            {
                g.Key.ClubId,
                g.Key.Year,
                AthleteCount = g.Select(p => p.AthleteId).Distinct().Count(),
            })
            .ToListAsync(cancellationToken);

        List<int> years = athleteCounts.Select(c => c.Year).Distinct().ToList();
        Dictionary<int, HashSet<string>> winnersByYear = await WinnersByYearAsync(years, today, cancellationToken);
        var countsByClub = athleteCounts.ToLookup(c => c.ClubId);

        return clubs
            .Select(club =>
            {
                List<ClubSeasonYear> seasonYears = countsByClub[club.ClubId]
                    .OrderBy(c => c.Year)
                    .Select(c => new ClubSeasonYear(
                        c.Year,
                        c.AthleteCount,
                        winnersByYear.TryGetValue(c.Year, out HashSet<string>? winners) && winners.Contains(club.Slug)))
                    .ToList();

                return new ClubSummary(
                    club.Slug,
                    club.Title,
                    club.TitleShort,
                    club.LogoImageFilename,
                    seasonYears.Any(y => y.Year >= activeFromYear),
                    activeMemberCounts.GetValueOrDefault(club.ClubId),
                    seasonYears.Count(y => y.IsTeamCompetitionWinner),
                    seasonYears);
            })
            .ToList();
    }

    private async Task<Dictionary<int, HashSet<string>>> WinnersByYearAsync(
        List<int> years,
        DateTime today,
        CancellationToken cancellationToken)
    {
        if (years.Count == 0)
        {
            return [];
        }

        List<TeamPointRow> rows = await TeamPointRows.ForYearsAsync(_dbContext, years, cancellationToken);
        HashSet<int> finalYears = await FinalTeamCompetitionSeason.YearsAsync(_dbContext, years, today, cancellationToken);

        return rows
            .Where(r => finalYears.Contains(r.Year))
            .GroupBy(r => r.Year)
            .ToDictionary(g => g.Key, g => ClubTeamStandings.RankedFirst(g.Key, g.ToList()));
    }
}
