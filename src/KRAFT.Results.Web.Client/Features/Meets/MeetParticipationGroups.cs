using System.Globalization;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets;

internal static class MeetParticipationGroups
{
    internal const string OpenAgeCategorySlug = "open";

    private static readonly StringComparer IcelandicNames = StringComparer.Create(CultureInfo.GetCultureInfo("is-IS"), false);

    internal static IEnumerable<IGrouping<GenderAgeCategory, MeetParticipation>> ByGenderAndAgeCategory(
        IEnumerable<MeetParticipation> participations) =>
        ByGenderAndAgeCategory(participations, x => new GenderAgeCategory(x.Gender, x.AgeCategory, x.AgeCategorySlug));

    internal static IEnumerable<IGrouping<GenderAgeCategory, MeetRegisteredLifter>> ByGenderAndAgeCategory(
        IEnumerable<MeetRegisteredLifter> lifters) =>
        ByGenderAndAgeCategory(lifters, x => new GenderAgeCategory(x.Gender, x.AgeCategory, x.AgeCategorySlug));

    // "Skráðir keppendur" ranks a class by current result, then older result, then lifters without one; an older result
    // ranks below every current one, also when it is higher.
    internal static IEnumerable<MeetRegisteredLifter> InBestResultOrder(IEnumerable<MeetRegisteredLifter> lifters) =>
        lifters
            .OrderBy(x => x.BestResult switch
            {
                { Year: null } => 0,
                not null => 1,
                null => 2,
            })
            .ThenByDescending(x => x.BestResult?.Value)
            .ThenBy(x => x.Athlete, IcelandicNames);

    // At a meet with open and age classes everyone competes in the open class, ranked by the stored place, and
    // each other age class lists its own lifters again, ranked by their place within that class.
    // A selected open class shows only the open classes; another selected slug only its own classes.
    internal static List<AgeClassResults> ForOpenAndAgeClasses(
        IEnumerable<MeetParticipation> participations,
        string? selectedAgeCategorySlug)
    {
        List<MeetParticipation> classified = [.. participations.Where(x => !string.IsNullOrEmpty(x.AgeCategory))];

        IEnumerable<AgeClassResults> openClasses = classified
            .GroupBy(x => x.Gender)
            .OrderByDescending(x => x.Key)
            .Select(x => new AgeClassResults(x.Key, OpenAgeCategorySlug.ToAgeCategoryLabel(), [.. x], RankedByAgeCategoryPlace: false));

        IEnumerable<AgeClassResults> ownClasses = ByGenderAndAgeCategory(classified.Where(x => x.AgeCategorySlug != OpenAgeCategorySlug))
            .Select(x => new AgeClassResults(x.Key.Gender, x.Key.AgeCategory, [.. x], RankedByAgeCategoryPlace: true));

        return selectedAgeCategorySlug switch
        {
            null => [.. openClasses, .. ownClasses],
            OpenAgeCategorySlug => [.. openClasses],
            _ => [.. ownClasses],
        };
    }

    internal static int AgeCategoryRank(string ageCategorySlug) =>
        Array.IndexOf(Constants.AgeCategoryOrder, ageCategorySlug.Length > 0 ? char.ToUpperInvariant(ageCategorySlug[0]) : ' ');

    internal static IEnumerable<IGrouping<string, MeetParticipation>> ByWeightCategory(
        IEnumerable<MeetParticipation> participations) =>
        participations
            .GroupBy(x => x.WeightCategory)
            .OrderBy(x => x.Max(y => y.WeightCategoryMaxWeight));

    internal static IEnumerable<MeetParticipation> InRankOrder(IEnumerable<MeetParticipation> participations) =>
        participations
            .OrderBy(x => x.Disqualified)
            .ThenBy(x => x.Rank <= 0)
            .ThenBy(x => x.Rank)
            .ThenBy(x => x.Athlete);

    // The results entry page keeps a row where it is while places change as results are typed.
    internal static IEnumerable<MeetParticipation> InNameOrder(IEnumerable<MeetParticipation> participations) =>
        participations.OrderBy(x => x.Athlete, IcelandicNames);

    internal static IEnumerable<MeetParticipation> InAgeCategoryPlaceOrder(IEnumerable<MeetParticipation> participations) =>
        participations
            .OrderBy(x => x.AgeCategoryPlace is null)
            .ThenBy(x => x.AgeCategoryPlace)
            .ThenBy(x => x.Athlete);

    // In the points view the lifters arrive in rank order and form one group without a weight-class label.
    internal static List<(string WeightClass, List<MeetParticipation> Lifters)> ForResults(
        IEnumerable<MeetParticipation> participations,
        bool byPoints,
        bool byAgeCategoryPlace = false) =>
        byPoints
            ? [(string.Empty, participations.ToList())]
            : ByWeightCategory(participations)
                .Select(g => (g.Key, (byAgeCategoryPlace ? InAgeCategoryPlaceOrder(g) : InRankOrder(g)).ToList()))
                .ToList();

    // Women first, as in the class view; the API leaves disqualified and zero-total lifters unranked.
    internal static IEnumerable<IGrouping<string, MeetParticipation>> ByPointsRank(
        IEnumerable<MeetParticipation> participations) =>
        participations
            .Where(x => x.PointsRank is not null)
            .OrderBy(x => x.PointsRank)
            .GroupBy(x => x.Gender)
            .OrderByDescending(x => x.Key);

    private static IEnumerable<IGrouping<GenderAgeCategory, T>> ByGenderAndAgeCategory<T>(
        IEnumerable<T> lifters,
        Func<T, GenderAgeCategory> key) =>
        lifters
            .GroupBy(key)
            .Where(x => !string.IsNullOrEmpty(x.Key.AgeCategory))
            .OrderBy(x => AgeCategoryRank(x.Key.AgeCategorySlug))
            .ThenBy(x => x.Key.AgeCategorySlug)
            .ThenByDescending(x => x.Key.Gender);

    internal readonly record struct GenderAgeCategory(string Gender, string AgeCategory, string AgeCategorySlug);

    internal sealed record AgeClassResults(
        string Gender,
        string AgeCategory,
        IReadOnlyList<MeetParticipation> Lifters,
        bool RankedByAgeCategoryPlace);
}
