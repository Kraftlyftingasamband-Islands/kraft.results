using System.Data;

using KRAFT.Results.Contracts.Records;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace KRAFT.Results.WebApi.Features.Records.Standards;

internal sealed class SaveRecordStandardsHandler(
    ILogger<SaveRecordStandardsHandler> logger,
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider,
    RecordComputationChannel channel)
{
    public async Task<Result> Handle(SaveRecordStandardsCommand command, CancellationToken cancellationToken)
    {
        Result<User> caller = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (caller.IsFailure)
        {
            return caller.Error;
        }

        string username = caller.FromResult().Username;

        Result<RecordBoardScope> board = await RecordBoardScope.ResolveAsync(
            command.Gender,
            command.AgeCategory,
            command.EquipmentType,
            command.Era,
            dbContext,
            timeProvider,
            cancellationToken);

        if (board.IsFailure)
        {
            return board.Error;
        }

        // A JSON body can leave out the list, whatever its type says.
        if (command.Entries is null)
        {
            return RecordErrors.InvalidStandardSlot;
        }

        if (command.Entries.Count == 0)
        {
            return Result.Success();
        }

        RecordBoardScope scope = board.FromResult();

        if (scope.Era is null)
        {
            return RecordErrors.InvalidStandardSlot;
        }

        Result<List<StandardChange>> changes = await ResolveChangesAsync(scope, scope.Era, command.Entries, cancellationToken);

        if (changes.IsFailure)
        {
            return changes.Error;
        }

        Result<List<SlotKey>> saved = await SaveAsync(scope.Era, changes.FromResult(), username, cancellationToken);

        if (saved.IsFailure)
        {
            return saved.Error;
        }

        // The standards are committed, so a client that leaves now must not stop the rebuild.
        List<SlotKey> savedSlots = saved.FromResult();
        await channel.WriteAsync(savedSlots, CancellationToken.None);

        logger.LogInformation(
            "Standards of {SlotCount} record slots on board {Gender}/{AgeCategory}/{EquipmentType} of era {Era} saved by {Username}",
            savedSlots.Count,
            scope.Gender.Value,
            scope.AgeCategory,
            scope.EquipmentType,
            scope.Era.Slug,
            username);

        return Result.Success();
    }

    private async Task<Result<List<StandardChange>>> ResolveChangesAsync(
        RecordBoardScope scope,
        Era era,
        IReadOnlyList<RecordStandardEntry> entries,
        CancellationToken cancellationToken)
    {
        int ageCategoryId = await dbContext.Set<AgeCategory>()
            .Where(ac => ac.Slug == scope.AgeCategory)
            .Select(ac => ac.AgeCategoryId)
            .SingleAsync(cancellationToken);
        List<BoardWeightCategory> weightCategories = await scope.ListWeightCategoriesAsync(dbContext, cancellationToken);

        HashSet<SlotKey> listedSlots = [];
        List<(SlotKey Slot, decimal? Weight)> slots = [];

        foreach (RecordStandardEntry? entry in entries)
        {
            BoardWeightCategory? weightCategory = weightCategories.Find(wc => wc.Slug == entry?.WeightClass);

            if (entry is null
                || weightCategory is null
                || !RecordCategoryExtensions.TryParseLiftSlug(entry.Lift, out RecordCategory lift))
            {
                return RecordErrors.InvalidStandardSlot;
            }

            SlotKey slot = new(era.EraId, ageCategoryId, weightCategory.WeightCategoryId, lift, scope.IsClassic);

            if (!listedSlots.Add(slot))
            {
                return RecordErrors.InvalidStandardSlot;
            }

            slots.Add((slot, entry.Weight));
        }

        List<StandardChange> changes = [];

        foreach ((SlotKey slot, decimal? value) in slots)
        {
            if (value is null)
            {
                changes.Add(new StandardChange(slot, null));
                continue;
            }

            Result<StandardWeight> weight = StandardWeight.Create(value.Value);

            if (weight.IsFailure)
            {
                return weight.Error;
            }

            changes.Add(new StandardChange(slot, weight.FromResult()));
        }

        return changes;
    }

    // Returns the slots whose standards were written; removing a standard that is not there writes nothing.
    private async Task<Result<List<SlotKey>>> SaveAsync(
        Era era,
        List<StandardChange> changes,
        string username,
        CancellationToken cancellationToken)
    {
        IExecutionStrategy strategy = dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync<Result<List<SlotKey>>>(async () =>
        {
            // A retry must not add the rows of the try before it again.
            dbContext.ChangeTracker.Clear();

            await using IDbContextTransaction transaction =
                await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            await RecordWriteLock.AcquireAsync(dbContext, cancellationToken);

            ILookup<SlotKey, StandardRow> standardsBySlot = await LoadStandardsAsync(changes, cancellationToken);

            if (changes.Exists(c => standardsBySlot[c.Slot].FirstOrDefault() is { HasLifter: true }))
            {
                return RecordErrors.StandardHasLifter;
            }

            List<SlotKey> savedSlots = [];
            List<int> replacedIds = [];

            foreach (StandardChange change in changes)
            {
                List<StandardRow> replaced = standardsBySlot[change.Slot].Where(s => !s.HasLifter).ToList();

                if (change.Weight is null && replaced.Count == 0)
                {
                    continue;
                }

                savedSlots.Add(change.Slot);
                replacedIds.AddRange(replaced.Select(s => s.RecordId));

                if (change.Weight is not null)
                {
                    DateOnly date = replaced.Count == 0 ? era.StartDate : replaced.Max(s => s.Date);
                    dbContext.Set<Record>().Add(Record.CreateStandard(change.Slot, change.Weight, date, username));
                }
            }

            await dbContext.Set<Record>()
                .Where(r => replacedIds.Contains(r.RecordId))
                .ExecuteDeleteAsync(cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return savedSlots;
        });
    }

    private async Task<ILookup<SlotKey, StandardRow>> LoadStandardsAsync(
        List<StandardChange> changes,
        CancellationToken cancellationToken)
    {
        // Every change is on the same board, so the slots differ only in weight class and lift.
        SlotKey board = changes[0].Slot;
        List<int> weightCategoryIds = changes.Select(c => c.Slot.WeightCategoryId).Distinct().ToList();

        List<StandardRow> rows = await dbContext.Set<Record>()
            .Where(r => r.EraId == board.EraId)
            .Where(r => r.AgeCategoryId == board.AgeCategoryId)
            .Where(r => r.IsRaw == board.IsRaw)
            .Where(r => weightCategoryIds.Contains(r.WeightCategoryId))
            .StandardsGoverningFirst()
            .Select(r => new StandardRow(r.RecordId, r.WeightCategoryId, r.RecordCategoryId, r.Date, r.AttemptId != null))
            .ToListAsync(cancellationToken);

        return rows.ToLookup(r => board with { WeightCategoryId = r.WeightCategoryId, RecordCategory = r.Lift });
    }

    private sealed record class StandardChange(SlotKey Slot, StandardWeight? Weight);

    private sealed record class StandardRow(int RecordId, int WeightCategoryId, RecordCategory Lift, DateOnly Date, bool HasLifter);
}
