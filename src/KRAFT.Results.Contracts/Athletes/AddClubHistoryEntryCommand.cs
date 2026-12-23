namespace KRAFT.Results.Contracts.Athletes;

public sealed record class AddClubHistoryEntryCommand(
    int ClubId,
    DateOnly StartDate,
    bool HasBoardExemption);
