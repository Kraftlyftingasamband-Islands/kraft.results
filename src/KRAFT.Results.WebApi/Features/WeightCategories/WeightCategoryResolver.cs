using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.WeightCategories;

internal sealed class WeightCategoryResolver(ResultsDbContext dbContext)
{
    private readonly ResultsDbContext _dbContext = dbContext;

    public async Task<WeightCategory?> ResolveAsync(
        DateTime meetStartDate,
        Gender gender,
        string ageCategorySlug,
        decimal bodyWeight,
        CancellationToken cancellationToken)
    {
        List<WeightCategory> eligibleCategories = await _dbContext.ValidOn(meetStartDate, gender)
            .Where(WeightCategoryQueries.OpenTo(ageCategorySlug))
            .ToListAsync(cancellationToken);

        return WeightCategory.FindBestFit(eligibleCategories, bodyWeight);
    }
}
