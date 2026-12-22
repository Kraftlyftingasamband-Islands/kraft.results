using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace KRAFT.Results.WebApi.Features.Athletes;

internal static partial class AthleteNameSearch
{
    public static string CollapseWhitespace(string value)
    {
        return WhitespaceRun().Replace(value, " ").Trim();
    }

    public static string Fold(string value)
    {
        string lowered = CollapseWhitespace(value).ToLowerInvariant()
            .Replace("ð", "d", StringComparison.Ordinal)
            .Replace("þ", "th", StringComparison.Ordinal)
            .Replace("æ", "ae", StringComparison.Ordinal);

        StringBuilder builder = new(lowered.Length);
        foreach (char c in lowered.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRun();
}
