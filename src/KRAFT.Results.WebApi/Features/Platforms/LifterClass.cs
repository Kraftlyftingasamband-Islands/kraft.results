using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Platforms;

// A class is gender, age category and weight class. Class order: women before men, then age category (sub-juniors,
// juniors, open, masters), then weight class by upper limit (DOMAIN.md § Groups and platforms).
internal sealed record class LifterClass(Gender Gender, string AgeCategorySlug, int WeightCategoryId, string WeightCategory, decimal WeightCategoryMaxWeight)
{
    internal static readonly IComparer<LifterClass> Order = Comparer<LifterClass>.Create(Compare);

    private const string OpenAgeCategorySlug = "open";

    internal string Key => $"{Gender.Value}-{AgeCategorySlug}-{WeightCategoryId}";

    // "Konur 57 kg", with the age category after it when it is not the open class.
    internal string Label
    {
        get
        {
            string label = $"{Gender.Value.ToGenderGroupLabel()} {WeightCategory} kg";
            string ageCategory = AgeCategorySlug.ToAgeCategoryLabel(Gender.Value);

            return AgeCategorySlug == OpenAgeCategorySlug || ageCategory.Length == 0 ? label : $"{label}, {ageCategory}";
        }
    }

    private static int Compare(LifterClass? x, LifterClass? y)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);

        int compared = (x.Gender == Gender.Female ? 0 : 1).CompareTo(y.Gender == Gender.Female ? 0 : 1);
        compared = compared != 0 ? compared : AgeRank(x.AgeCategorySlug).CompareTo(AgeRank(y.AgeCategorySlug));
        compared = compared != 0 ? compared : string.CompareOrdinal(x.AgeCategorySlug, y.AgeCategorySlug);
        compared = compared != 0 ? compared : x.WeightCategoryMaxWeight.CompareTo(y.WeightCategoryMaxWeight);
        return compared != 0 ? compared : x.WeightCategoryId.CompareTo(y.WeightCategoryId);
    }

    private static int AgeRank(string slug)
    {
        int rank = slug.Length > 0 ? Array.IndexOf(Constants.AgeCategoryOrder, char.ToUpperInvariant(slug[0])) : -1;
        return rank < 0 ? Constants.AgeCategoryOrder.Length : rank;
    }
}
