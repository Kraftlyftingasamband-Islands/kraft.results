using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Remove;

internal sealed class RemoveClubHistoryEntryHandler(ILogger<RemoveClubHistoryEntryHandler> logger, ResultsDbContext dbContext)
{
    public async Task<Result> Handle(string slug, int clubHistoryEntryId, CancellationToken cancellationToken)
    {
        Athlete? athlete = await dbContext.GetAthleteWithClubHistoryAsync(slug, cancellationToken);

        if (athlete is null)
        {
            return AthleteErrors.AthleteNotFound;
        }

        Result result = athlete.RemoveClubHistoryEntry(clubHistoryEntryId);

        if (result.IsFailure)
        {
            logger.LogWarning("Failed to remove club history entry {EntryId} of athlete {Slug}: {Code}", clubHistoryEntryId, slug, result.Error.Code);
            return result;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
