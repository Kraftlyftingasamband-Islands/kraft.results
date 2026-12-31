using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Platforms.Live;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

// The openers a weigh-in saves only once they are confirmed: not loadable, missing, or heavier than any Icelandic record
// in the lift (DOMAIN.md § Weigh-in). None of them breaks a rule of the weigh-in, so none is refused.
internal static class OpenerWarnings
{
    // Judges the openers as they will be after the save. An exempt lift is one whose opener the form can no longer change.
    internal static async Task<Result> CheckAsync(
        ResultsDbContext dbContext,
        Meet meet,
        Gender gender,
        IReadOnlyDictionary<Discipline, decimal> openers,
        IReadOnlyCollection<Discipline> exempt,
        CancellationToken cancellationToken)
    {
        Dictionary<RecordCategory, decimal> records = await LoadHeaviestRecordsAsync(dbContext, meet, gender, cancellationToken);
        List<string> warnings = [];

        foreach (Discipline lift in meet.Category.GetDisciplines().Where(d => !exempt.Contains(d)))
        {
            string name = Name(lift);

            if (!openers.TryGetValue(lift, out decimal weight))
            {
                warnings.Add($"{name}: opnun vantar.");
                continue;
            }

            if (!WeightRules.IsMultiple(weight))
            {
                warnings.Add($"{name}: {WeightRules.Kg(weight)} er ekki margfeldi af 2,5 kg.");
            }

            if (Heaviest(records, lift) is decimal record && weight > record)
            {
                warnings.Add($"{name}: {WeightRules.Kg(weight)} er þyngra en þyngsta Íslandsmet í greininni, {WeightRules.Kg(record)}.");
            }
        }

        return warnings.Count == 0 ? Result.Success() : WeighInErrors.OpenersQuestionable(string.Join(' ', warnings));
    }

    // The heaviest current record of each category over every weight class and age class, standards included, for the
    // meet's equipment in the era of its start date.
    private static async Task<Dictionary<RecordCategory, decimal>> LoadHeaviestRecordsAsync(
        ResultsDbContext dbContext,
        Meet meet,
        Gender gender,
        CancellationToken cancellationToken)
    {
        DateOnly meetDate = DateOnly.FromDateTime(meet.StartDate);
        bool isRaw = meet.IsRaw;

        return await dbContext.Set<Record>()
            .Where(r => r.IsCurrent
                && r.Weight > 0
                && r.IsRaw == isRaw
                && r.Era.StartDate <= meetDate
                && r.Era.EndDate >= meetDate
                && r.WeightCategory.Gender == gender)
            .GroupBy(r => r.RecordCategoryId)
            .Select(g => new { Category = g.Key, Weight = g.Max(r => r.Weight) })
            .ToDictionaryAsync(r => r.Category, r => r.Weight, cancellationToken);
    }

    // A record of a lift alone counts for the lift as one set in powerlifting does.
    private static decimal? Heaviest(Dictionary<RecordCategory, decimal> records, Discipline lift)
    {
        RecordCategory[] categories = lift switch
        {
            Discipline.Squat => [RecordCategory.Squat],
            Discipline.Bench => [RecordCategory.Bench, RecordCategory.BenchSingle],
            _ => [RecordCategory.Deadlift, RecordCategory.DeadliftSingle],
        };

        return categories.Max(c => records.TryGetValue(c, out decimal weight) ? weight : (decimal?)null);
    }

    private static string Name(Discipline lift) => lift switch
    {
        Discipline.Squat => Constants.Squat,
        Discipline.Bench => Constants.Bench,
        _ => Constants.Deadlift,
    };
}
