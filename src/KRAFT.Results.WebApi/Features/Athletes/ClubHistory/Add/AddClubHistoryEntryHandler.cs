using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Add;

internal sealed class AddClubHistoryEntryHandler(
    ILogger<AddClubHistoryEntryHandler> logger,
    ResultsDbContext dbContext,
    ResultClubSync resultClubSync,
    IHttpContextService httpContextService)
{
    public async Task<Result<int>> Handle(string slug, AddClubHistoryEntryCommand command, CancellationToken cancellationToken)
    {
        Result<(ClubHistoryEntry Entry, int ChangedResultCount)> result = await ApplyAsync(slug, command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 } sqlEx
            && sqlEx.Message.Contains("IX_ClubHistory_AthleteId_StartDate", StringComparison.Ordinal))
        {
            // A concurrent request stored an entry on the same date after this one passed the in-memory check.
            logger.LogWarning(ex, "Club history entry for athlete {Slug} collided with a concurrent entry on {StartDate}", slug, command.StartDate);
            return ClubHistoryErrors.DuplicateStartDate;
        }

        return result.FromResult().Entry.ClubHistoryEntryId;
    }

    // Runs the same change as saving and discards it; the request's DbContext is never saved.
    public async Task<Result<ClubHistoryChangePreview>> Preview(string slug, AddClubHistoryEntryCommand command, CancellationToken cancellationToken)
    {
        Result<(ClubHistoryEntry Entry, int ChangedResultCount)> result = await ApplyAsync(slug, command, cancellationToken);

        return result.IsFailure
            ? result.Error
            : new ClubHistoryChangePreview(result.FromResult().ChangedResultCount);
    }

    private async Task<Result<(ClubHistoryEntry Entry, int ChangedResultCount)>> ApplyAsync(string slug, AddClubHistoryEntryCommand command, CancellationToken cancellationToken)
    {
        Result<User> creator = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (creator.IsFailure)
        {
            return creator.Error;
        }

        Athlete? athlete = await dbContext.GetAthleteWithClubHistoryAsync(slug, cancellationToken);

        if (athlete is null)
        {
            return AthleteErrors.AthleteNotFound;
        }

        Club? club = await dbContext.GetClubAsync(command.ClubId, cancellationToken);

        if (club is null)
        {
            return ClubErrors.ClubDoesNotExist(command.ClubId);
        }

        ClubTimeline before = ClubTimeline.Of(athlete.ClubHistory);
        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(creator.FromResult(), club, command.StartDate, command.HasBoardExemption);

        if (result.IsFailure)
        {
            logger.LogWarning("Failed to add a club history entry for athlete {Slug}: {Code}", slug, result.Error.Code);
            return result.Error;
        }

        ClubTimeline after = ClubTimeline.Of(athlete.ClubHistory);
        Result stays = await dbContext.CheckClubAdminStaysAsync(athlete, after, cancellationToken);

        if (stays.IsFailure)
        {
            logger.LogWarning("Failed to add a club history entry for athlete {Slug}: {Code}", slug, stays.Error.Code);
            return stays.Error;
        }

        Result<int> synced = await resultClubSync.SyncAthleteAsync(athlete.AthleteId, before, after, cancellationToken);

        if (synced.IsFailure)
        {
            logger.LogWarning("Failed to add a club history entry for athlete {Slug}: {Code}", slug, synced.Error.Code);
            return synced.Error;
        }

        return (result.FromResult(), synced.FromResult());
    }
}
