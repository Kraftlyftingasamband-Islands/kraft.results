using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// A weight is a record attempt when it is at least 0.5 kg above the current record of a slot the lift counts for
// (docs/ipf-technical-rules-2026.md § 6.2). A slot without a record, or with a 0 kg standard, makes none.
internal sealed class RecordAttemptCheck(ResultsDbContext dbContext, RecordSlotResolver resolver)
{
    internal async Task<bool> IsRecordAttemptAsync(int participationId, Discipline discipline, decimal weight, CancellationToken cancellationToken) =>
        await RecordToBeatAsync(participationId, discipline, weight, cancellationToken) is not null;

    // The highest current record among the slots the weight beats, or null when it beats none.
    internal async Task<decimal?> RecordToBeatAsync(int participationId, Discipline discipline, decimal weight, CancellationToken cancellationToken)
    {
        IReadOnlyCollection<SlotKey> slots = await resolver.ResolveLiftSlotsAsync(participationId, discipline, cancellationToken);
        decimal? highest = null;

        foreach (SlotKey slot in slots)
        {
            decimal? current = await dbContext.Set<Record>()
                .AsNoTracking()
                .Where(r => r.IsCurrent
                    && r.EraId == slot.EraId
                    && r.AgeCategoryId == slot.AgeCategoryId
                    && r.WeightCategoryId == slot.WeightCategoryId
                    && r.RecordCategoryId == slot.RecordCategory
                    && r.IsRaw == slot.IsRaw)
                .MaxAsync(r => (decimal?)r.Weight, cancellationToken);

            if (current is decimal record && record > 0 && weight >= record + WeightRules.RecordMargin && (highest is null || record > highest))
            {
                highest = record;
            }
        }

        return highest;
    }
}
