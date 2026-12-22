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

    // True at a meet with open and age classes, where everyone is also in the open class.
    internal bool IsOpenAndAgeClasses { get; private init; }

    internal static MeetResultsFilterOptions For(IReadOnlyList<MeetParticipation> participations, bool isOpenAndAgeClasses = false)
    {
        HashSet<string> genderLabels = [.. participations.Select(p => p.Gender)];

        List<MeetResultsFilterChoice> genders = GenderOrder
            .Select(code => new MeetResultsFilterChoice(code, code.ToGenderGroupLabel()))
            .Where(choice => genderLabels.Contains(choice.Label))
            .ToList();

        IEnumerable<MeetResultsFilterChoice> registered = participations
            .Where(p => !string.IsNullOrEmpty(p.AgeCategorySlug) && !string.IsNullOrEmpty(p.AgeCategory))
            .Select(p => new MeetResultsFilterChoice(p.AgeCategorySlug, p.AgeCategory));

        MeetResultsFilterChoice openClass = new(
            MeetParticipationGroups.OpenAgeCategorySlug,
            MeetParticipationGroups.OpenAgeCategorySlug.ToAgeCategoryLabel());

        List<MeetResultsFilterChoice> ageCategories = registered
            .Concat(isOpenAndAgeClasses ? [openClass] : [])
            .DistinctBy(c => c.Value)
            .OrderBy(c => MeetParticipationGroups.AgeCategoryRank(c.Value))
            .ThenBy(c => c.Value, StringComparer.Ordinal)
            .ToList();

        return new MeetResultsFilterOptions(genders, ageCategories, participations.Count(p => p.HasRecord))
        {
            IsOpenAndAgeClasses = isOpenAndAgeClasses,
        };
    }
}
