namespace KRAFT.Results.Contracts.Nominations;

// The only club history entry of a lifter refused for time in a club, which the club may correct.
public sealed record class CorrectableClubHistoryEntry(int ClubHistoryEntryId, int ClubId, DateOnly StartDate);
