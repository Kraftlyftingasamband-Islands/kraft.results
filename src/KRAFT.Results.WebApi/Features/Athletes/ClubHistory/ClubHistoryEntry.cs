using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Users;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

internal sealed class ClubHistoryEntry
{
    internal const int UsernameMaxLength = 50;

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

    // Null on entries stored before the stamps were kept.
    public string? CreatedBy { get; private set; }

    public DateTime? CreatedOn { get; private set; }

    // Null while the entry has never been changed.
    public string? ChangedBy { get; private set; }

    public DateTime? ChangedOn { get; private set; }

    // A club entered this start date (DOMAIN.md § Club history); KRAFT sees who, when and the date before the club's
    // first change. A global admin's correction clears the mark.
    public string? EnteredByClubBy { get; private set; }

    public DateTime? EnteredByClubOn { get; private set; }

    public DateOnly? EnteredByClubPreviousStartDate { get; private set; }

    internal static ClubHistoryEntry Create(User creator, Club club, DateOnly startDate, bool hasBoardExemption = false, bool enteredByClub = false)
    {
        DateTime now = DateTime.UtcNow;

        return new()
        {
            ClubId = club.ClubId,
            Club = club,
            StartDate = startDate,
            HasBoardExemption = hasBoardExemption,
            CreatedBy = creator.Username,
            CreatedOn = now,
            EnteredByClubBy = enteredByClub ? creator.Username : null,
            EnteredByClubOn = enteredByClub ? now : null,
        };
    }

    // A corrected entry is no longer a guess; an exemption granted for it still stands.
    internal void Correct(User modifier, Club club, DateOnly startDate, bool byClub)
    {
        DateTime now = DateTime.UtcNow;

        if (byClub)
        {
            // Only the club's first change keeps the date before it; a date the club entered has none.
            if (EnteredByClubBy is null)
            {
                EnteredByClubPreviousStartDate = StartDate;
            }

            EnteredByClubBy = modifier.Username;
            EnteredByClubOn = now;
        }
        else
        {
            EnteredByClubBy = null;
            EnteredByClubOn = null;
            EnteredByClubPreviousStartDate = null;
        }

        ClubId = club.ClubId;
        Club = club;
        StartDate = startDate;
        IsEstimated = false;
        ChangedBy = modifier.Username;
        ChangedOn = now;
    }
}
