using KRAFT.Results.WebApi.Features.Meets;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.TeamCompetition;

// DOMAIN.md § Final team competition season.
internal static class FinalTeamCompetitionSeason
{
    internal static async Task<HashSet<int>> YearsAsync(
        ResultsDbContext dbContext,
        IReadOnlyCollection<int> years,
        DateTime today,
        CancellationToken cancellationToken)
    {
        List<int> openYears = years.Where(y => y >= today.Year).ToList();
        List<LatestMeet> latestMeets = [];

        if (openYears.Count > 0)
        {
            // PublishedResults alone does not finish a season: it is true from the moment a meet is created.
            latestMeets = await dbContext.Set<Meet>()
                .Where(m => m.IsInTeamCompetition)
                .Where(m => openYears.Contains(m.StartDate.Year))
                .Where(m => m.StartDate == dbContext.Set<Meet>()
                    .Where(o => o.IsInTeamCompetition && o.StartDate.Year == m.StartDate.Year)
                    .Max(o => o.StartDate))
                .Select(m => new LatestMeet(
                    m.StartDate.Year,
                    m.PublishedResults && m.Participations.Any(p => p.Attempts.Count > 0)))
                .ToListAsync(cancellationToken);
        }

        return years
            .Where(y => IsFinal(y, today.Year, latestMeets.Where(m => m.Year == y).Select(m => m.HasPublishedResults).ToList()))
            .ToHashSet();
    }

    // latestMeetsHavePublishedResults holds, for each team competition meet on the year's latest such
    // start date, whether it is published and has actual results.
    internal static bool IsFinal(int year, int currentYear, IReadOnlyCollection<bool> latestMeetsHavePublishedResults)
    {
        if (year < currentYear)
        {
            return true;
        }

        if (year > currentYear)
        {
            return false;
        }

        return latestMeetsHavePublishedResults.Count > 0 && latestMeetsHavePublishedResults.All(published => published);
    }

    private sealed record class LatestMeet(int Year, bool HasPublishedResults);
}
