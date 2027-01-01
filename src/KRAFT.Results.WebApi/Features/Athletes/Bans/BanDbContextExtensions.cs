using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Bans;

internal static class BanDbContextExtensions
{
    internal static Task<Athlete?> GetAthleteWithBansAsync(this DbContext dbContext, string slug, CancellationToken cancellationToken) =>
        dbContext.Set<Athlete>()
            .Include(a => a.Bans)
            .FirstOrDefaultAsync(a => a.Slug == slug, cancellationToken);
}
