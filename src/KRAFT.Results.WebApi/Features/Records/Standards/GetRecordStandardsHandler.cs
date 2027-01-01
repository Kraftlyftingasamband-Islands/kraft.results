using KRAFT.Results.Contracts.Records;
using KRAFT.Results.WebApi.Enums;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Records.Standards;

internal sealed class GetRecordStandardsHandler(ResultsDbContext dbContext)
{
    public async Task<List<RecordStandard>> Handle(RecordBoardScope scope, CancellationToken cancellationToken)
    {
        if (scope.Era is null)
        {
            return [];
        }

        int eraId = scope.Era.EraId;
        string ageCategory = scope.AgeCategory;
        bool isClassic = scope.IsClassic;
        List<BoardWeightCategory> weightCategories = await scope.ListWeightCategoriesAsync(dbContext, cancellationToken);
        List<int> weightCategoryIds = weightCategories.Select(wc => wc.WeightCategoryId).ToList();

        List<StandardRow> rows = await dbContext.Set<Record>()
            .Where(r => r.EraId == eraId)
            .Where(r => r.AgeCategory.Slug == ageCategory)
            .Where(r => r.IsRaw == isClassic)
            .Where(r => weightCategoryIds.Contains(r.WeightCategoryId))
            .StandardsGoverningFirst()
            .Select(r => new StandardRow(
                r.WeightCategoryId,
                r.RecordCategoryId,
                r.Weight,
                r.Attempt != null ? r.Attempt.Participation.Athlete.Firstname + " " + r.Attempt.Participation.Athlete.Lastname : null))
            .ToListAsync(cancellationToken);

        ILookup<(int WeightCategoryId, RecordCategory Lift), StandardRow> rowsBySlot = rows.ToLookup(r => (r.WeightCategoryId, r.Lift));

        return weightCategories
            .SelectMany(wc => RecordBoardScope.Lifts.Select(lift =>
            {
                StandardRow? governing = rowsBySlot[(wc.WeightCategoryId, lift)].FirstOrDefault();

                return new RecordStandard(
                    wc.Title,
                    wc.Slug,
                    lift.ToLiftSlug(),
                    governing is { Weight: > 0 } ? governing.Weight : null,
                    governing?.Athlete);
            }))
            .ToList();
    }

    private sealed record class StandardRow(int WeightCategoryId, RecordCategory Lift, decimal Weight, string? Athlete);
}
