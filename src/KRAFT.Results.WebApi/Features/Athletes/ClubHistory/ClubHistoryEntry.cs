using KRAFT.Results.WebApi.Features.Clubs;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

internal sealed class ClubHistoryEntry
{
    // For EF Core
    private ClubHistoryEntry()
    {
    }

    public int ClubHistoryEntryId { get; private set; }

    public int AthleteId { get; private set; }

    public Athlete Athlete { get; private set; } = default!;

    public int ClubId { get; private set; }

    public Club Club { get; private set; } = default!;

    public DateOnly StartDate { get; private set; }

    public bool IsEstimated { get; private set; }

    public bool HasBoardExemption { get; private set; }

    internal static ClubHistoryEntry Create(Club club, DateOnly startDate, bool hasBoardExemption = false) =>
        new()
        {
            ClubId = club.ClubId,
            Club = club,
            StartDate = startDate,
            HasBoardExemption = hasBoardExemption,
        };

    // A corrected entry is no longer a guess; an exemption granted for it still stands.
    internal void Correct(Club club, DateOnly startDate)
    {
        ClubId = club.ClubId;
        Club = club;
        StartDate = startDate;
        IsEstimated = false;
    }
}
