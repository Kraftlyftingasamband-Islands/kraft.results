using System.Globalization;

using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Rankings.Get;

internal abstract record class RankingYear
{
    internal const string AllYearsValue = "all";

    private RankingYear()
    {
    }

    internal static Result<RankingYear> Parse(string? value)
    {
        if (value is null)
        {
            return new Season();
        }

        string trimmed = value.Trim();

        if (string.Equals(trimmed, AllYearsValue, StringComparison.OrdinalIgnoreCase))
        {
            return new AllYears();
        }

        if (int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out int year) && year > 0)
        {
            return new Specific(year);
        }

        return RankingErrors.InvalidYear(value);
    }

    internal sealed record class AllYears : RankingYear;

    internal sealed record class Season : RankingYear;

    internal sealed record class Specific(int Year) : RankingYear;
}
