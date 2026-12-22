using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets;

// The choices a meet offers above its results. Address values are "f"/"m" for gender and the
// age-category slug; the participations carry the display labels ("Konur"/"Karlar").
public sealed record MeetResultsFilterOptions(
    IReadOnlyList<MeetResultsFilterChoice> Genders,
    IReadOnlyList<MeetResultsFilterChoice> AgeCategories,
    int RecordCount)
{
    private static readonly string[] GenderOrder = ["f", "m"];

    internal static MeetResultsFilterOptions For(IReadOnlyList<MeetParticipation> participations)
    {
        HashSet<string> genderLabels = [.. participations.Select(p => p.Gender)];

        List<MeetResultsFilterChoice> genders = GenderOrder
            .Select(code => new MeetResultsFilterChoice(code, code.ToGenderGroupLabel()))
            .Where(choice => genderLabels.Contains(choice.Label))
            .ToList();

        List<MeetResultsFilterChoice> ageCategories = participations
            .Where(p => !string.IsNullOrEmpty(p.AgeCategorySlug) && !string.IsNullOrEmpty(p.AgeCategory))
            .DistinctBy(p => p.AgeCategorySlug)
            .OrderBy(p => MeetParticipationGroups.AgeCategoryRank(p.AgeCategorySlug))
            .ThenBy(p => p.AgeCategorySlug, StringComparer.Ordinal)
            .Select(p => new MeetResultsFilterChoice(p.AgeCategorySlug, p.AgeCategory))
            .ToList();

        return new MeetResultsFilterOptions(genders, ageCategories, participations.Count(p => p.HasRecord));
    }
}
