using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Remove;

internal sealed class RemoveClubHistoryEntryHandler(ILogger<RemoveClubHistoryEntryHandler> logger, ResultsDbContext dbContext, ResultClubSync resultClubSync)
{
    public async Task<Result> Handle(string slug, int clubHistoryEntryId, CancellationToken cancellationToken)
    {
        Result<int> result = await ApplyAsync(slug, clubHistoryEntryId, cancellationToken);

        if (result.IsFailure)
        {
            return Result.Failure(result.Error);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    // Runs the same change as saving and discards it; the request's DbContext is never saved.
    public async Task<Result<ClubHistoryChangePreview>> Preview(string slug, int clubHistoryEntryId, CancellationToken cancellationToken)
    {
        Result<int> result = await ApplyAsync(slug, clubHistoryEntryId, cancellationToken);

        return result.IsFailure
            ? result.Error
            : new ClubHistoryChangePreview(result.FromResult());
    }

    private async Task<Result<int>> ApplyAsync(string slug, int clubHistoryEntryId, CancellationToken cancellationToken)
    {
        Athlete? athlete = await dbContext.GetAthleteWithClubHistoryAsync(slug, cancellationToken);

        if (athlete is null)
        {
            return AthleteErrors.AthleteNotFound;
        }

        ClubTimeline before = ClubTimeline.Of(athlete.ClubHistory);
        Result result = athlete.RemoveClubHistoryEntry(clubHistoryEntryId);

        if (result.IsFailure)
        {
            logger.LogWarning("Failed to remove club history entry {EntryId} of athlete {Slug}: {Code}", clubHistoryEntryId, slug, result.Error.Code);
            return result.Error;
        }

        ClubTimeline after = ClubTimeline.Of(athlete.ClubHistory);
        Result stays = await dbContext.CheckClubAdminStaysAsync(athlete, after, cancellationToken);

        if (stays.IsFailure)
        {
            logger.LogWarning("Failed to remove club history entry {EntryId} of athlete {Slug}: {Code}", clubHistoryEntryId, slug, stays.Error.Code);
            return stays.Error;
        }

        Result<int> synced = await resultClubSync.SyncAthleteAsync(athlete.AthleteId, before, after, cancellationToken);

        if (synced.IsFailure)
        {
            logger.LogWarning("Failed to remove club history entry {EntryId} of athlete {Slug}: {Code}", clubHistoryEntryId, slug, synced.Error.Code);
        }

        return synced;
    }
}
