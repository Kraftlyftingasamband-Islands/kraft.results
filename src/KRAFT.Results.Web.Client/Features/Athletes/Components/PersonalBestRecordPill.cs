using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Components.Cards;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components;

internal static class PersonalBestRecordPill
{
    internal static MetaPill? Create(IReadOnlyList<AthleteRecordMatch> matches)
    {
        if (matches.Count == 0)
        {
            return null;
        }

        string text = matches.Count == 1
            ? "★ Íslandsmet"
            : $"★ Íslandsmet ×{matches.Count}";

        string tooltip = string.Join("\n", matches.Select(BuildMatchLine));
        return new MetaPill(PillKind.Record, text, tooltip);
    }

    internal static string AriaLabelSuffix(IReadOnlyList<AthleteRecordMatch> matches) =>
        matches.Count > 0
            ? " — " + string.Join(", ", matches.Select(BuildMatchLine))
            : string.Empty;

    private static string BuildMatchLine(AthleteRecordMatch match)
    {
        string line = $"{match.AgeCategory} · {match.WeightCategory}";

        if (match.IsWithinPowerlifting)
        {
            return $"{line} (kraftlyftingar)";
        }

        if (match.IsSingleLift || match.IsStandaloneDiscipline)
        {
            return $"{line} (stök grein)";
        }

        return line;
    }
}
