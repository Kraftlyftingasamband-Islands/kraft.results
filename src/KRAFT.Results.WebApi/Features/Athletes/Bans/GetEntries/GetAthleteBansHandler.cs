using KRAFT.Results.Contracts.Athletes;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Bans.GetEntries;

internal sealed class GetAthleteBansHandler(ResultsDbContext dbContext)
{
    public async Task<List<AthleteBan>?> Handle(string slug, CancellationToken cancellationToken)
    {
        Athlete? athlete = await dbContext.Set<Athlete>()
            .AsNoTracking()
            .Include(a => a.Bans)
            .FirstOrDefaultAsync(a => a.Slug == slug, cancellationToken);

        // Ordered here, by date, because the stored values may carry a time of day.
        return athlete?.Bans
            .OrderByDescending(b => b.From)
            .ThenByDescending(b => b.To)
            .ThenByDescending(b => b.BanId)
            .Select(b => new AthleteBan(b.BanId, b.From, b.To))
            .ToList();
    }
}
