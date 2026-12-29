using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

internal static class PlatformQueries
{
    // The platforms a meet runs: those with at least one group, by number (DOMAIN.md § Displays and § Meet bar).
    internal static IQueryable<Platform> PlatformsWithGroup(this DbContext dbContext, int meetId) =>
        dbContext.Set<Platform>()
            .AsNoTracking()
            .Where(p => p.MeetId == meetId && dbContext.Set<LiftingGroup>().Any(g => g.PlatformId == p.PlatformId))
            .OrderBy(p => p.Number);
}
