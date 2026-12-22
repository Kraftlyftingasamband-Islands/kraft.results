using KRAFT.Results.Contracts.Records;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Enums;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Records.GetHistory;

internal sealed class GetRecordHistoryHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<Result<RecordHistoryResponse>> Handle(
        RecordBoardScope scope,
        string weightClass,
        string lift,
        CancellationToken cancellationToken)
    {
        if (!RecordCategoryExtensions.TryParseLiftSlug(lift, out RecordCategory recordCategory))
        {
            return RecordErrors.UnknownLift;
        }

        List<BoardWeightCategory> weightCategories = await scope.ListWeightCategoriesAsync(dbContext, cancellationToken);
        int index = weightCategories.FindIndex(wc => wc.Slug == weightClass);

        if (scope.Era is null || index < 0)
        {
            return RecordErrors.UnknownWeightCategory;
        }

        BoardWeightCategory weightCategory = weightCategories[index];
        int eraId = scope.Era.EraId;
        string ageCategory = scope.AgeCategory;
        bool isClassic = scope.IsClassic;

        List<SlotRow> rows = await dbContext.Set<Record>()
            .Where(r => r.EraId == eraId)
            .Where(r => r.AgeCategory.Slug == ageCategory)
            .Where(r => r.WeightCategoryId == weightCategory.WeightCategoryId)
            .Where(r => r.RecordCategoryId == recordCategory)
            .Where(r => r.IsRaw == isClassic)
            .Select(r => new SlotRow(
                r.RecordId,
                r.Date,
                r.Attempt != null ? r.Attempt.Participation.Athlete.Firstname + " " + r.Attempt.Participation.Athlete.Lastname : null,
                r.Attempt != null ? r.Attempt.Participation.Athlete.Slug : null,
                r.Weight,
                r.Attempt != null ? r.Attempt.Participation.Weight.Value : (decimal?)null,
                r.Attempt != null ? r.Attempt.Participation.Meet.Title + " " + r.Attempt.Participation.Meet.StartDate.Year : null,
                r.Attempt != null ? r.Attempt.Participation.Meet.Slug : null,
                r.IsStandard))
            .ToListAsync(cancellationToken);

        // The board shows the heaviest row; a standard of 0 kg is a placeholder, not a record.
        SlotRow? best = rows
            .OrderByDescending(r => r.Weight)
            .ThenByDescending(r => r.RecordId)
            .FirstOrDefault();
        int? currentRecordId = best is { Weight: > 0 } ? best.RecordId : null;

        List<RecordHistoryEntry> entries = [];
        RecordHistoryEntry? current = null;
        decimal? previousWeight = null;

        foreach (SlotRow row in rows
            .Where(r => r.Weight > 0)
            .OrderBy(r => r.Date)
            .ThenBy(r => r.Weight)
            .ThenBy(r => r.RecordId))
        {
            decimal? gain = row.Weight - previousWeight;
            RecordHistoryEntry entry = new(
                row.Date,
                row.Athlete,
                row.AthleteSlug,
                row.Weight,
                row.BodyWeight,
                row.Meet,
                row.MeetSlug,
                row.RecordId == currentRecordId,
                row.IsStandard,
                gain > 0 ? gain : null);

            entries.Add(entry);
            previousWeight = row.Weight;

            if (entry.IsCurrent)
            {
                current = entry;
            }
        }

        return new RecordHistoryResponse(
            scope.Gender.Value,
            scope.AgeCategory,
            scope.EquipmentType,
            scope.IsCurrentEra ? null : scope.Era.Slug,
            ToWeightClass(weightCategory),
            recordCategory.ToLiftSlug(),
            DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime),
            index > 0 ? ToWeightClass(weightCategories[index - 1]) : null,
            index < weightCategories.Count - 1 ? ToWeightClass(weightCategories[index + 1]) : null,
            current,
            entries);
    }

    private static RecordWeightClass ToWeightClass(BoardWeightCategory weightCategory) =>
        new(weightCategory.Slug, weightCategory.Title);

    private sealed record class SlotRow(
        int RecordId,
        DateOnly Date,
        string? Athlete,
        string? AthleteSlug,
        decimal Weight,
        decimal? BodyWeight,
        string? Meet,
        string? MeetSlug,
        bool IsStandard);
}
