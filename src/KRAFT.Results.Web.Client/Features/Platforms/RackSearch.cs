using System.Globalization;

using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Platforms;

internal static class RackSearch
{
    private static readonly CompareInfo Icelandic = CultureInfo.GetCultureInfo("is-IS").CompareInfo;

    // The meet's lifters that match the text: the lifter with exactly that lot number, then lot numbers that begin with
    // it, then names that contain it.
    internal static IReadOnlyList<RackSearchResult> Find(MeetRacks racks, string text)
    {
        string query = text.Trim();

        if (query.Length == 0)
        {
            return [];
        }

        return racks.Groups
            .SelectMany(g => g.Lifters.Select(l => new RackSearchResult(l.AthleteSlug, l.Name, l.LotNo, g.GroupId, $"Holl {g.Number}")))
            .Concat(racks.Unplaced.Select(l => new RackSearchResult(l.AthleteSlug, l.Name, l.LotNo, null, "Án holls")))
            .Select(r => (Result: r, Rank: Rank(r, query)))
            .Where(x => x.Rank is not null)
            .OrderBy(x => x.Rank)
            .ThenBy(x => x.Rank == 2 ? null : x.Result.LotNo)
            .ThenBy(x => x.Result.Name, Comparer<string>.Create((a, b) => Icelandic.Compare(a, b, CompareOptions.IgnoreCase)))
            .Select(x => x.Result)
            .ToList();
    }

    private static int? Rank(RackSearchResult lifter, string query)
    {
        string? lot = lifter.LotNo?.ToString(CultureInfo.InvariantCulture);

        if (lot == query)
        {
            return 0;
        }

        if (lot?.StartsWith(query, StringComparison.Ordinal) == true)
        {
            return 1;
        }

        return Icelandic.IndexOf(lifter.Name, query, CompareOptions.IgnoreCase) >= 0 ? 2 : null;
    }
}
