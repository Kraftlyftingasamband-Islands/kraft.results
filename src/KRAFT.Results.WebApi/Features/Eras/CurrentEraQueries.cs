using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Eras;

internal static class CurrentEraQueries
{
    /// <summary>
    /// Finds the current era: the one with the latest start date that is not after <paramref name="today"/>.
    /// An era stays current after its end date until a later one starts. Null when no era has started.
    /// </summary>
    internal static Task<Era?> FindCurrentEraAsync(
        this ResultsDbContext dbContext,
        DateOnly today,
        CancellationToken cancellationToken) =>
        dbContext.Set<Era>()
            .AsNoTracking()
            .Where(e => e.StartDate <= today)
            .OrderByDescending(e => e.StartDate)
            .FirstOrDefaultAsync(cancellationToken);
}
