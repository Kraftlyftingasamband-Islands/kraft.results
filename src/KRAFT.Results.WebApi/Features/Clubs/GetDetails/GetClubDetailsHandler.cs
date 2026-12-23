using System.Linq.Expressions;

using KRAFT.Results.Contracts.Clubs;

using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.TeamCompetition;

using Microsoft.EntityFrameworkCore;

using static KRAFT.Results.WebApi.Features.TeamCompetition.TeamStandingsBuilder;

namespace KRAFT.Results.WebApi.Features.Clubs.GetDetails;

internal sealed class GetClubDetailsHandler
{
    private readonly ResultsDbContext _dbContext;

    public GetClubDetailsHandler(ResultsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<ClubDetails?> Handle(string slug, CancellationToken cancellationToken)
    {
        DateTime today = DateTime.UtcNow.Date;
        int activeFromYear = today.Year - 1;
        Expression<Func<Participation, bool>> competed = Competed.On(today);

        IQueryable<AthleteWithCurrentClub> athletes = _dbContext.Set<Athlete>()
            .WithCurrentClub(DateOnly.FromDateTime(today));

        ClubDetails? details = await _dbContext.Set<Club>()
            .Where(x => x.Slug == slug)
            .Select(x => new ClubDetails(
                x.Slug,
                x.Title,
                x.TitleShort,
                x.TitleFull,
                x.Country.Value,
                x.LogoImageFilename,
                activeFromYear,
                new List<ClubSeasonYear>(),
                athletes
                    .Where(m => m.Club != null && m.Club.ClubId == x.ClubId)
                    .Select(m => m.Athlete)
                    .OrderBy(x => x.Firstname)
                    .ThenBy(x => x.Lastname)
                    .ThenBy(x => x.DateOfBirth)
                    .Select(a => new
                    {
                        a.Slug,
                        Name = $"{a.Firstname} {a.Lastname}",
                        YearOfBirth = a.DateOfBirth != null && a.DateOfBirth.Value.Year > 1 ? a.DateOfBirth.Value.Year : (int?)null,
                        ParticipationCount = a.Participations.Count,
                        a.ProfileImageFilename,
                        LastCompetedYear = a.Participations
                            .AsQueryable()
                            .Where(competed)
                            .Max(p => (int?)p.Meet.StartDate.Year),
                    })
                    .Select(m => new ClubMember(
                        m.Slug,
                        m.Name,
                        m.YearOfBirth,
                        m.ParticipationCount,
                        m.ProfileImageFilename,
                        m.LastCompetedYear,
                        m.LastCompetedYear != null && m.LastCompetedYear >= activeFromYear))
                    .ToList()))
            .FirstOrDefaultAsync(cancellationToken);

        if (details is null)
        {
            return null;
        }

        var athleteCounts = await _dbContext.Set<Participation>()
            .WhereClubResults(slug, today)
            .GroupBy(p => p.Meet.StartDate.Year)
            .OrderByDescending(g => g.Key)
            .Select(g => new { Year = g.Key, AthleteCount = g.Select(p => p.AthleteId).Distinct().Count() })
            .ToListAsync(cancellationToken);

        if (athleteCounts.Count == 0)
        {
            return details;
        }

        List<int> years = athleteCounts.Select(y => y.Year).ToList();
        List<TeamPointRow> rows = await TeamPointRows.ForYearsAsync(_dbContext, years, cancellationToken);
        HashSet<int> finalYears = await FinalTeamCompetitionSeason.YearsAsync(_dbContext, years, today, cancellationToken);
        ILookup<int, TeamPointRow> rowsByYear = rows.ToLookup(r => r.Year);

        List<ClubSeasonYear> seasonYears = athleteCounts
            .Select(y => new ClubSeasonYear(
                y.Year,
                y.AthleteCount,
                finalYears.Contains(y.Year) && IsRankedFirst(slug, y.Year, rowsByYear[y.Year].ToList())))
            .ToList();

        return details with { SeasonYears = seasonYears };
    }

    private static bool IsRankedFirst(string slug, int year, List<TeamPointRow> rows) =>
        rows.Count > 0 && ClubTeamStandings.For(slug, year, rows).Any(s => s.Rank == 1);
}
