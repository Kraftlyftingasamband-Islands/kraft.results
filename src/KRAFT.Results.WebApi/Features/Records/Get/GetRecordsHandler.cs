using KRAFT.Results.Contracts.Records;
using KRAFT.Results.WebApi.Enums;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Records.Get;

internal sealed class GetRecordsHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
{
    private const int NewRecordMonths = 3;

    private static readonly RecordCategory[] DisplayCategories =
    [
        RecordCategory.Squat,
        RecordCategory.Bench,
        RecordCategory.Deadlift,
        RecordCategory.Total,
        RecordCategory.BenchSingle,
        RecordCategory.DeadliftSingle,
    ];

    public async Task<List<RecordGroup>> Handle(
        RecordBoardScope scope,
        CancellationToken cancellationToken)
    {
        if (scope.Era is null)
        {
            return [];
        }

        int eraId = scope.Era.EraId;
        DateOnly? newSince = scope.IsCurrentEra
            ? DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime).AddMonths(-NewRecordMonths)
            : null;
        bool isClassic = scope.IsClassic;
        string ageCategory = scope.AgeCategory;

        List<BoardWeightCategory> activeWeightCategories = await scope.ListWeightCategoriesAsync(dbContext, cancellationToken);

        if (activeWeightCategories.Count == 0)
        {
            return [];
        }

        List<int> activeWeightCategoryIds = activeWeightCategories
            .Select(wc => wc.WeightCategoryId)
            .ToList();

        // Query 2: Fetch all candidate records (no IsCurrent filter)
        List<RawRecordData> candidateRecords = await dbContext.Set<Record>()
            .Where(r => r.EraId == eraId)
            .Where(r => activeWeightCategoryIds.Contains(r.WeightCategoryId))
            .Where(r => r.AgeCategory.Slug == ageCategory)
            .Where(r => r.IsRaw == isClassic)
            .Where(r => r.RecordCategoryId != RecordCategory.TotalWilks && r.RecordCategoryId != RecordCategory.TotalIpfPoints)
            .Select(r => new RawRecordData(
                r.RecordId,
                r.RecordCategoryId,
                r.WeightCategoryId,
                r.Attempt != null ? r.Attempt.Participation.Athlete.Firstname + " " + r.Attempt.Participation.Athlete.Lastname : null,
                r.Attempt != null ? r.Attempt.Participation.Athlete.Slug : null,
                r.Attempt != null ? r.Attempt.Participation.Athlete.DateOfBirth!.Value.Year : (int?)null,
                r.Attempt != null ? r.Attempt.Participation.Weight.Value : (decimal?)null,
                r.Weight,
                r.Date,
                r.Attempt != null ? r.Attempt.Participation.Meet.Slug : null,
                r.IsStandard))
            .ToListAsync(cancellationToken);

        // C# step: Group by (WeightCategoryId, RecordCategoryId), pick highest Weight (then RecordId as tiebreaker)
        Dictionary<(int WeightCategoryId, RecordCategory RecordCategoryId), RawRecordData> bestRecords = candidateRecords
            .GroupBy(r => (r.WeightCategoryId, r.RecordCategoryId))
            .ToDictionary(
                g => g.Key,
                g => g
                    .OrderByDescending(r => r.Weight)
                    .ThenByDescending(r => r.RecordId)
                    .First());

        // Cross-product: For each record category × each weight category, emit the best record or a placeholder
        List<RecordGroup> groups = DisplayCategories
            .Select(category => new RecordGroup(
                category.ToDisplayName(),
                category.ToLiftSlug(),
                activeWeightCategories
                    .Select(wc =>
                    {
                        (int WeightCategoryId, RecordCategory RecordCategoryId) key = (wc.WeightCategoryId, category);

                        if (bestRecords.TryGetValue(key, out RawRecordData? record))
                        {
                            return new RecordEntry(
                                record.RecordId,
                                wc.Title,
                                wc.Slug,
                                record.Athlete,
                                record.AthleteSlug,
                                record.BirthYear,
                                record.BodyWeight,
                                record.Weight,
                                record.Date,
                                record.MeetSlug,
                                record.Athlete is null,
                                IsNew(record, newSince));
                        }

                        return new RecordEntry(
                            0,
                            wc.Title,
                            wc.Slug,
                            null,
                            null,
                            null,
                            null,
                            0m,
                            default,
                            null,
                            false,
                            false);
                    })
                    .ToList()))
            .ToList();

        return groups;
    }

    // A 0 kg standard is a placeholder that reads as no record, so it is never new.
    private static bool IsNew(RawRecordData record, DateOnly? newSince) =>
        newSince is not null && record.Weight > 0 && record.Date >= newSince;

    private sealed record RawRecordData(
        int RecordId,
        RecordCategory RecordCategoryId,
        int WeightCategoryId,
        string? Athlete,
        string? AthleteSlug,
        int? BirthYear,
        decimal? BodyWeight,
        decimal Weight,
        DateOnly Date,
        string? MeetSlug,
        bool IsStandard);
}
