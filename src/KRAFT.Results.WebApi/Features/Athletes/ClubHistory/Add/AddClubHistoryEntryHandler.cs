using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Add;

internal sealed class AddClubHistoryEntryHandler(ILogger<AddClubHistoryEntryHandler> logger, ResultsDbContext dbContext)
{
    public async Task<Result<int>> Handle(string slug, AddClubHistoryEntryCommand command, CancellationToken cancellationToken)
    {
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

        Result<ClubHistoryEntry> result = athlete.AddClubHistoryEntry(club, command.StartDate, command.HasBoardExemption);

        if (result.IsFailure)
        {
            logger.LogWarning("Failed to add a club history entry for athlete {Slug}: {Code}", slug, result.Error.Code);
            return result.Error;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return result.FromResult().ClubHistoryEntryId;
    }
}
