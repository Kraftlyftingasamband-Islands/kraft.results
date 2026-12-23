namespace KRAFT.Results.Contracts.Athletes;

public sealed record class CorrectClubHistoryEntryCommand(
    int ClubId,
    DateOnly StartDate);
