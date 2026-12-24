using System.Linq.Expressions;

using KRAFT.Results.WebApi.Features.EraWeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.WeightCategories;

// DOMAIN.md § Weight class: the era classes valid on the meet date, for the gender; juniors-only classes
// count only for the subjunior and junior age categories.
internal static class WeightCategoryQueries
{
    internal static IQueryable<WeightCategory> ValidOn(this DbContext dbContext, DateTime meetStartDate, Gender gender) =>
        dbContext.Set<EraWeightCategory>()
            .Where(ewc => (ewc.FromDate == null || ewc.FromDate <= meetStartDate)
                       && (ewc.ToDate == null || ewc.ToDate >= meetStartDate))
            .Select(ewc => ewc.WeightCategory)
            .Where(wc => wc.Gender == gender);

    internal static Expression<Func<WeightCategory, bool>> OpenTo(string ageCategorySlug) =>
        wc => !wc.JuniorsOnly || ageCategorySlug == "subjunior" || ageCategorySlug == "junior";
}
