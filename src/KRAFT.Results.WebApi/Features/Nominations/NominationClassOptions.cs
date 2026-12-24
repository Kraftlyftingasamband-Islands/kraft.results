using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations;

// The age categories and weight classes the registration page offers, from the era classes valid on the meet date.
internal sealed class NominationClassOptions
{
    private readonly Dictionary<string, List<WeightCategory>> _byGender;

    private NominationClassOptions(Dictionary<string, List<WeightCategory>> byGender)
    {
        _byGender = byGender;
    }

    internal static async Task<NominationClassOptions> LoadAsync(DbContext dbContext, DateOnly meetStartDate, CancellationToken cancellationToken)
    {
        Dictionary<string, List<WeightCategory>> byGender = [];

        foreach (Gender gender in new[] { Gender.Male, Gender.Female })
        {
            byGender[gender.Value] = await dbContext.ValidOn(meetStartDate.ToDateTime(TimeOnly.MinValue), gender)
                .AsNoTracking()
                .OrderBy(w => w.MaxWeight)
                .ToListAsync(cancellationToken);
        }

        return new NominationClassOptions(byGender);
    }

    internal List<NominationAgeCategoryOption> For(IReadOnlyList<string> ageCategorySlugs, Gender gender) =>
        ageCategorySlugs
            .Select(slug => new NominationAgeCategoryOption(slug, slug.ToAgeCategoryLabel(gender.Value), WeightOptions(slug, gender)))
            .ToList();

    private List<NominationWeightCategoryOption> WeightOptions(string ageCategorySlug, Gender gender) =>
        _byGender[gender.Value]
            .Where(WeightCategoryQueries.OpenTo(ageCategorySlug).Compile())
            .Select(w => new NominationWeightCategoryOption(w.WeightCategoryId, w.Title))
            .ToList();
}
