using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Eras;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace KRAFT.Results.WebApi.Features.Records.ComputeRecords;

internal sealed class RecordReferenceDataCache(
    ResultsDbContext dbContext,
    IMemoryCache memoryCache)
{
    private const string ErasCacheKey = "records:eras";
    private const string AgeCategorySlugsCacheKey = "records:age-category-slugs";
    private static readonly TimeSpan CacheExpiration = TimeSpan.FromHours(1);

    private readonly ResultsDbContext _dbContext = dbContext;
    private readonly IMemoryCache _memoryCache = memoryCache;

    internal async Task<List<Era>> GetErasAsync(CancellationToken cancellationToken)
    {
        List<Era>? eras = await _memoryCache.GetOrCreateAsync(
            ErasCacheKey,
            async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheExpiration;
                return await _dbContext.Set<Era>()
                    .AsNoTracking()
                    .ToListAsync(cancellationToken);
            });

        return eras ?? [];
    }

    internal async Task<Dictionary<string, int>> GetAgeCategorySlugMapAsync(
        CancellationToken cancellationToken)
    {
        Dictionary<string, int>? slugToIdMap = await _memoryCache.GetOrCreateAsync(
            AgeCategorySlugsCacheKey,
            async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheExpiration;
                return await _dbContext.Set<AgeCategory>()
                    .Where(ac => ac.Slug != null)
                    .ToDictionaryAsync(
                        ac => ac.Slug!,
                        ac => ac.AgeCategoryId,
                        cancellationToken);
            });

        return slugToIdMap ?? [];
    }
}
