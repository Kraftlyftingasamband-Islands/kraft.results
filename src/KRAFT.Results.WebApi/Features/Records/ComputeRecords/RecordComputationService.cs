using System.Data;

using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using static KRAFT.Results.WebApi.Features.Records.RecordSlotRebuilder;

namespace KRAFT.Results.WebApi.Features.Records.ComputeRecords;

internal sealed class RecordComputationService(
    ResultsDbContext dbContext,
    RecordSlotResolver slotResolver,
    RecordReferenceDataCache referenceData,
    ILogger<RecordComputationService> logger)
{
    private readonly ResultsDbContext _dbContext = dbContext;
    private readonly RecordSlotResolver _slotResolver = slotResolver;
    private readonly RecordReferenceDataCache _referenceData = referenceData;
    private readonly ILogger<RecordComputationService> _logger = logger;

    internal async Task ComputeRecordsAsync(
        int attemptId,
        CancellationToken cancellationToken)
    {
        int? participationId = await _dbContext.Set<Attempt>()
            .Where(a => a.AttemptId == attemptId)
            .Select(a => (int?)a.ParticipationId)
            .FirstOrDefaultAsync(cancellationToken);

        if (participationId is null)
        {
            _logger.LogWarning(
                "Skipping record computation: attempt {AttemptId} not found",
                attemptId);
            return;
        }

        IReadOnlyCollection<SlotKey> affectedSlots =
            await _slotResolver.ResolveAffectedSlotsAsync([participationId.Value], cancellationToken);

        if (affectedSlots.Count == 0)
        {
            return;
        }

        await RebuildSlotsAsync(affectedSlots, cancellationToken);
    }

    internal async Task RebuildSlotsAsync(
        IReadOnlyCollection<SlotKey> affectedSlots,
        CancellationToken cancellationToken)
    {
        List<Era> eras = await _referenceData.GetErasAsync(cancellationToken);

        Dictionary<string, int> slugToIdMap =
            await _referenceData.GetAgeCategorySlugMapAsync(cancellationToken);

        await FullRebuildSlotsAsync(
            [.. affectedSlots],
            eras,
            slugToIdMap,
            cancellationToken);
    }

    private async Task FullRebuildSlotsAsync(
        IReadOnlyList<SlotKey> affectedSlots,
        List<Era> eras,
        Dictionary<string, int> slugToIdMap,
        CancellationToken cancellationToken)
    {
        HashSet<int> weightCategoryIds = affectedSlots
            .Select(s => s.WeightCategoryId)
            .ToHashSet();

        HashSet<bool> isRawValues = affectedSlots
            .Select(s => s.IsRaw)
            .ToHashSet();

        IExecutionStrategy strategy =
            _dbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using IDbContextTransaction transaction =
                await _dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.RepeatableRead,
                    cancellationToken);

            // Attempts are read under the lock so none of them can be deleted before the rebuilt records are committed.
            await RecordWriteLock.AcquireAsync(_dbContext, cancellationToken);

            List<Attempt> allAttempts = await _dbContext.Set<Attempt>()
                .AsNoTracking()
                .Include(a => a.Participation)
                    .ThenInclude(p => p.Meet)
                .Include(a => a.Participation)
                    .ThenInclude(p => p.Athlete)
                        .ThenInclude(a => a.Bans)
                .Include(a => a.Participation)
                    .ThenInclude(p => p.AgeCategory)
                .Where(a => a.Good)
                .Where(a => a.Weight > 0)
                .Where(a => a.Participation.Meet.RecordsPossible && a.Participation.Meet.PublishedResults)
                .Where(a => a.Participation.Athlete.Country == Country.Iceland)
                .Where(a => weightCategoryIds.Contains(
                    a.Participation.WeightCategoryId))
                .Where(a => isRawValues.Contains(a.Participation.Meet.IsRaw))
                .ToListAsync(cancellationToken);

            List<SlotAttempt> disciplineSlotAttempts =
                BuildSlotAttempts(allAttempts, eras, slugToIdMap);

            List<SlotAttempt> totalSlotAttempts =
                BuildTotalSlotAttempts(allAttempts, eras, slugToIdMap);

            await RebuildSlotsContentAsync(
                affectedSlots,
                disciplineSlotAttempts,
                totalSlotAttempts,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        });
    }

    private async Task RebuildSlotsContentAsync(
        IReadOnlyList<SlotKey> affectedSlots,
        List<SlotAttempt> disciplineSlotAttempts,
        List<SlotAttempt> totalSlotAttempts,
        CancellationToken cancellationToken)
    {
        ILookup<string, Record> allRecordsBySlot =
            await BatchLoadSlotRecordsAsync(
                affectedSlots,
                _dbContext,
                cancellationToken);

        foreach (SlotKey slot in affectedSlots)
        {
            string slotKey = FormatSlotKey(
                slot.EraId,
                slot.AgeCategoryId,
                slot.WeightCategoryId,
                slot.RecordCategory,
                slot.IsRaw);

            List<SlotAttempt> slotAttempts =
                slot.RecordCategory == RecordCategory.Total
                    ? FilterAndOrderForChain(totalSlotAttempts, slotKey)
                    : FilterAndOrderForChain(disciplineSlotAttempts, slotKey);

            StandardRecordInfo? standardRecord =
                GetStandardRecord(slot, allRecordsBySlot);

            decimal startWeight = standardRecord is not null
                ? Math.Abs(standardRecord.Weight)
                : 0m;

            List<ExpectedRecord> expectedChain =
                ComputeExpectedChain(
                    slotAttempts,
                    startWeight);

            SlotReconciliationResult result =
                ReconcileSlot(slot, expectedChain, allRecordsBySlot);

            await ApplyReconciliationResultAsync(
                result,
                cancellationToken);
        }
    }

    private async Task ApplyReconciliationResultAsync(
        SlotReconciliationResult result,
        CancellationToken cancellationToken)
    {
        if (result.RecordIdsToDelete.Count > 0)
        {
            await _dbContext.Set<Record>()
                .Where(r => result.RecordIdsToDelete.Contains(r.RecordId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        if (result.RecordIdsToDemote.Count > 0)
        {
            await _dbContext.Set<Record>()
                .Where(r => result.RecordIdsToDemote.Contains(r.RecordId))
                .ExecuteUpdateAsync(
                    s => s.SetProperty(r => r.IsCurrent, false),
                    cancellationToken);
        }

        if (result.RecordIdsToSetCurrent.Count > 0)
        {
            await _dbContext.Set<Record>()
                .Where(r => result.RecordIdsToSetCurrent.Contains(
                    r.RecordId))
                .ExecuteUpdateAsync(
                    s => s.SetProperty(r => r.IsCurrent, true),
                    cancellationToken);
        }

        foreach ((int recordId, decimal weight) in result.WeightUpdates)
        {
            await _dbContext.Set<Record>()
                .Where(r => r.RecordId == recordId)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(r => r.Weight, weight),
                    cancellationToken);
        }

        if (result.RecordsToCreate.Count > 0)
        {
            _dbContext.Set<Record>().AddRange(result.RecordsToCreate);
            await _dbContext.SaveChangesAsync(cancellationToken);
            _dbContext.ChangeTracker.Clear();
        }
    }
}
