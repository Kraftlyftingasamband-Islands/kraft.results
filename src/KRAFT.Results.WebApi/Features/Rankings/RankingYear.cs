using System.Globalization;

using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;

namespace KRAFT.Results.WebApi.Features.Rankings;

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

    // Null means every year.
    internal abstract Task<int?> ResolveAsync(ResultsDbContext dbContext, DateTime today, CancellationToken cancellationToken);

    internal sealed record class AllYears : RankingYear
    {
        internal override Task<int?> ResolveAsync(ResultsDbContext dbContext, DateTime today, CancellationToken cancellationToken) =>
            Task.FromResult<int?>(null);
    }

    internal sealed record class Season : RankingYear
    {
        internal override async Task<int?> ResolveAsync(ResultsDbContext dbContext, DateTime today, CancellationToken cancellationToken) =>
            await SeasonYear.ChooseAsync(dbContext, today, cancellationToken);
    }

    internal sealed record class Specific(int Year) : RankingYear
    {
        internal override Task<int?> ResolveAsync(ResultsDbContext dbContext, DateTime today, CancellationToken cancellationToken) =>
            Task.FromResult<int?>(Year);
    }
}
