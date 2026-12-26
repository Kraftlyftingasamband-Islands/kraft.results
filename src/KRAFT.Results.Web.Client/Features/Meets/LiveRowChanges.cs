using System.Globalization;

using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets;

// The result rows a live update changed: rows that are new, or that show a different attempt, total, place, points
// or record mark.
internal static class LiveRowChanges
{
    internal static IReadOnlySet<int> Between(IReadOnlyList<MeetParticipation> before, IReadOnlyList<MeetParticipation> after)
    {
        Dictionary<int, Shown> shownBefore = before
            .GroupBy(p => p.ParticipationId)
            .ToDictionary(g => g.Key, g => Shown.Of(g.First()));

        return after
            .Where(p => !shownBefore.TryGetValue(p.ParticipationId, out Shown? shown) || shown != Shown.Of(p))
            .Select(p => p.ParticipationId)
            .ToHashSet();
    }

    // Attempts is a sequence, which record equality would compare by reference, so it is compared as text.
    private sealed record class Shown(
        string Attempts,
        decimal Total,
        decimal IpfPoints,
        int Rank,
        int? AgeCategoryPlace,
        int? PointsRank,
        bool Disqualified,
        bool IsTotalRecord,
        bool HasRecord)
    {
        internal static Shown Of(MeetParticipation p) =>
            new(
                string.Join(
                    ';',
                    p.Attempts
                        .OrderBy(a => a.Discipline)
                        .ThenBy(a => a.Round)
                        .Select(a => string.Create(CultureInfo.InvariantCulture, $"{a.Discipline}/{a.Round}/{a.Weight}/{a.IsGood}/{a.IsRecord}"))),
                p.Total,
                p.IpfPoints,
                p.Rank,
                p.AgeCategoryPlace,
                p.PointsRank,
                p.Disqualified,
                p.IsTotalRecord,
                p.HasRecord);
    }
}
