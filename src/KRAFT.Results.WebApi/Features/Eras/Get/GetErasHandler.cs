using KRAFT.Results.Contracts.Eras;
using KRAFT.Results.WebApi.Features.Records;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Eras.Get;

internal sealed class GetErasHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<List<EraSummary>> Handle(CancellationToken cancellationToken)
    {
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        int? currentEraId = (await dbContext.FindCurrentEraAsync(today, cancellationToken))?.EraId;

        List<EraSummary> eras = await dbContext.Set<Era>()
            .Where(e => e.Slug != null)
            .Where(e => e.StartDate <= today)
            .Where(e => e.EraId == currentEraId || dbContext.Set<Record>().Any(r => r.EraId == e.EraId && r.IsCurrent))
            .OrderBy(e => e.StartDate)
            .Select(e => new EraSummary(
                e.EraId,
                e.Title,
                e.Slug!,
                e.StartDate,
                e.EndDate,
                dbContext.Set<Record>().Any(r => r.EraId == e.EraId && r.IsCurrent && r.IsRaw),
                dbContext.Set<Record>().Any(r => r.EraId == e.EraId && r.IsCurrent && !r.IsRaw),
                e.EraId == currentEraId))
            .ToListAsync(cancellationToken);

        return eras;
    }
}
