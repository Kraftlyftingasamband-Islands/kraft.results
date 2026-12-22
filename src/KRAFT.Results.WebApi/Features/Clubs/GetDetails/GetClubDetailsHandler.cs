using KRAFT.Results.Contracts.Clubs;

using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;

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

        // A member competed when they have a participation with attempts, for any club,
        // in a meet with published results that has started (DOMAIN.md § Club).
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
                x.Athletes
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
                            .Where(p => p.Attempts.Count > 0 && p.Meet.PublishedResults && p.Meet.StartDate <= today)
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

        List<ClubSeasonYear> seasonYears = await _dbContext.Set<Participation>()
            .Where(ClubResults.Of(slug, today))
            .GroupBy(p => p.Meet.StartDate.Year)
            .OrderByDescending(g => g.Key)
            .Select(g => new ClubSeasonYear(g.Key, g.Select(p => p.AthleteId).Distinct().Count()))
            .ToListAsync(cancellationToken);

        return details with { SeasonYears = seasonYears };
    }
}
