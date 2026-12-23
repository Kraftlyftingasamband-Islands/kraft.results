using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Correct;

internal sealed class CorrectClubHistoryEntryHandler(ILogger<CorrectClubHistoryEntryHandler> logger, ResultsDbContext dbContext)
{
    public async Task<Result> Handle(string slug, int clubHistoryEntryId, CorrectClubHistoryEntryCommand command, CancellationToken cancellationToken)
    {
        Athlete? athlete = await dbContext.GetAthleteWithClubHistoryAsync(slug, cancellationToken);

        if (athlete is null)
        {
            return AthleteErrors.AthleteNotFound;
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

        Result result = athlete.CorrectClubHistoryEntry(clubHistoryEntryId, club, command.StartDate);

        if (result.IsFailure)
        {
            logger.LogWarning("Failed to correct club history entry {EntryId} of athlete {Slug}: {Code}", clubHistoryEntryId, slug, result.Error.Code);
            return result;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
