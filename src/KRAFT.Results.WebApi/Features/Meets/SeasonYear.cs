using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets;

// DOMAIN.md § Season year.
internal static class SeasonYear
{
    internal static async Task<int> ChooseAsync(ResultsDbContext dbContext, DateTime today, CancellationToken cancellationToken)
    {
        int currentYear = today.Year;

        bool currentYearHasEligibleMeet = await dbContext.Set<Meet>()
            .Where(m => m.StartDate <= today)
            .NewestWithPublishedResults()
            .AnyAsync(m => m.StartDate.Year == currentYear, cancellationToken);

        return Choose(currentYear, currentYearHasEligibleMeet);
    }

    internal static int Choose(int currentYear, bool currentYearHasEligibleMeet) =>
        currentYearHasEligibleMeet ? currentYear : currentYear - 1;
}
