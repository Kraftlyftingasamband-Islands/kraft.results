using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Services;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Correct;

internal sealed class CorrectClubHistoryEntryHandler(
    ILogger<CorrectClubHistoryEntryHandler> logger,
    ResultsDbContext dbContext,
    ResultClubSync resultClubSync,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, int clubHistoryEntryId, CorrectClubHistoryEntryCommand command, CancellationToken cancellationToken)
    {
        Result<int> result = await ApplyAsync(slug, clubHistoryEntryId, command, cancellationToken);

        if (result.IsFailure)
        {
            return Result.Failure(result.Error);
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

        return Result.Success();
    }

    // Runs the same change as saving and discards it; the request's DbContext is never saved.
    public async Task<Result<ClubHistoryChangePreview>> Preview(string slug, int clubHistoryEntryId, CorrectClubHistoryEntryCommand command, CancellationToken cancellationToken)
    {
        Result<int> result = await ApplyAsync(slug, clubHistoryEntryId, command, cancellationToken);

        return result.IsFailure
            ? result.Error
            : new ClubHistoryChangePreview(result.FromResult());
    }

    private async Task<Result<int>> ApplyAsync(string slug, int clubHistoryEntryId, CorrectClubHistoryEntryCommand command, CancellationToken cancellationToken)
    {
        Result<ClubAdminAccess> accessResult = await ClubAdminAccess.ForCallerAsync(dbContext, httpContextService, cancellationToken);

        if (accessResult.IsFailure)
        {
            return accessResult.Error;
        }

        ClubAdminAccess access = accessResult.FromResult();
        Athlete? athlete = await dbContext.GetAthleteWithClubHistoryAsync(slug, cancellationToken);

        if (athlete is null)
        {
            return AthleteErrors.AthleteNotFound;
        }

        if (!access.IsGlobalAdmin)
        {
            Result allowed = CheckClubMayCorrect(access, athlete, clubHistoryEntryId, command);

            if (allowed.IsFailure)
            {
                logger.LogWarning("Refused club correction of club history entry {EntryId} of athlete {Slug}: {Code}", clubHistoryEntryId, slug, allowed.Error.Code);
                return allowed.Error;
            }
        }

        // Checked before the club so an unknown entry answers 404 even when the club is unknown too.
        if (athlete.ClubHistory.All(e => e.ClubHistoryEntryId != clubHistoryEntryId))
        {
            return ClubHistoryErrors.EntryNotFound;
        }

        Club? club = await dbContext.GetClubAsync(command.ClubId, cancellationToken);

        if (club is null)
        {
            return ClubErrors.ClubDoesNotExist(command.ClubId);
        }

        ClubTimeline before = ClubTimeline.Of(athlete.ClubHistory);
        Result result = athlete.CorrectClubHistoryEntry(access.Caller, clubHistoryEntryId, club, command.StartDate, byClub: !access.IsGlobalAdmin);

        if (result.IsFailure)
        {
            logger.LogWarning("Failed to correct club history entry {EntryId} of athlete {Slug}: {Code}", clubHistoryEntryId, slug, result.Error.Code);
            return result.Error;
        }

        ClubTimeline after = ClubTimeline.Of(athlete.ClubHistory);
        Result stays = await dbContext.CheckClubAdminStaysAsync(athlete, after, cancellationToken);

        if (stays.IsFailure)
        {
            logger.LogWarning("Failed to correct club history entry {EntryId} of athlete {Slug}: {Code}", clubHistoryEntryId, slug, stays.Error.Code);
            return stays.Error;
        }

        Result<int> synced = await resultClubSync.SyncAthleteAsync(athlete.AthleteId, before, after, cancellationToken);

        if (synced.IsFailure)
        {
            logger.LogWarning("Failed to correct club history entry {EntryId} of athlete {Slug}: {Code}", clubHistoryEntryId, slug, synced.Error.Code);
        }

        return synced;
    }

    // A club corrects only the joining date of a lifter whose history is that one entry in its own club, and never to
    // a future date; club switches stay with KRAFT (DOMAIN.md § Club history).
    private Result CheckClubMayCorrect(ClubAdminAccess access, Athlete athlete, int clubHistoryEntryId, CorrectClubHistoryEntryCommand command)
    {
        if (athlete.ClubHistory.Count != 1)
        {
            return ClubAdminErrors.Forbidden;
        }

        ClubHistoryEntry entry = athlete.ClubHistory.Single();

        if (entry.ClubHistoryEntryId != clubHistoryEntryId || entry.ClubId != access.ClubId || command.ClubId != entry.ClubId)
        {
            return ClubAdminErrors.Forbidden;
        }

        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        return command.StartDate > today
            ? ClubHistoryErrors.StartDateInFuture
            : Result.Success();
    }
}
