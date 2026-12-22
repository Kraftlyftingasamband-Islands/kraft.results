using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets;

internal static class MeetParticipationGroups
{
    internal static IEnumerable<IGrouping<GenderAgeCategory, MeetParticipation>> ByGenderAndAgeCategory(
        IEnumerable<MeetParticipation> participations) =>
        participations
            .Where(x => !string.IsNullOrEmpty(x.AgeCategory))
            .GroupBy(x => new GenderAgeCategory(x.Gender, x.AgeCategory, x.AgeCategorySlug))
            .OrderBy(x => AgeCategoryRank(x.Key.AgeCategorySlug))
            .ThenBy(x => x.Key.AgeCategorySlug)
            .ThenByDescending(x => x.Key.Gender);

    internal static int AgeCategoryRank(string ageCategorySlug) =>
        Array.IndexOf(Constants.AgeCategoryOrder, ageCategorySlug.Length > 0 ? char.ToUpperInvariant(ageCategorySlug[0]) : ' ');

    internal static IEnumerable<IGrouping<string, MeetParticipation>> ByWeightCategory(
        IEnumerable<MeetParticipation> participations) =>
        participations
            .GroupBy(x => x.WeightCategory)
            .OrderBy(x => x.Max(y => y.BodyWeight));

    internal static IEnumerable<MeetParticipation> InRankOrder(IEnumerable<MeetParticipation> participations) =>
        participations
            .OrderBy(x => x.Disqualified)
            .ThenBy(x => x.Rank <= 0)
            .ThenBy(x => x.Rank)
            .ThenBy(x => x.Athlete);

    // In the points view the lifters arrive in rank order and form one group without a weight-class label.
    internal static List<(string WeightClass, List<MeetParticipation> Lifters)> ForResults(
        IEnumerable<MeetParticipation> participations,
        bool byPoints) =>
        byPoints
            ? [(string.Empty, participations.ToList())]
            : ByWeightCategory(participations)
                .Select(g => (g.Key, InRankOrder(g).ToList()))
                .ToList();

    // Women first, as in the class view; the API leaves disqualified and zero-total lifters unranked.
    internal static IEnumerable<IGrouping<string, MeetParticipation>> ByPointsRank(
        IEnumerable<MeetParticipation> participations) =>
        participations
            .Where(x => x.PointsRank is not null)
            .OrderBy(x => x.PointsRank)
            .GroupBy(x => x.Gender)
            .OrderByDescending(x => x.Key);

    internal readonly record struct GenderAgeCategory(string Gender, string AgeCategory, string AgeCategorySlug);
}
