using KRAFT.Results.WebApi.Features.EraWeightCategories;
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
        List<WeightCategory> eligibleCategories = await _dbContext.Set<EraWeightCategory>()
            .Where(ewc => (ewc.FromDate == null || ewc.FromDate <= meetStartDate)
                       && (ewc.ToDate == null || ewc.ToDate >= meetStartDate))
            .Select(ewc => ewc.WeightCategory)
            .Where(wc => wc.Gender == gender)
            .Where(wc => !wc.JuniorsOnly || ageCategorySlug == "subjunior" || ageCategorySlug == "junior")
            .ToListAsync(cancellationToken);

        return WeightCategory.FindBestFit(eligibleCategories, bodyWeight);
    }
}
