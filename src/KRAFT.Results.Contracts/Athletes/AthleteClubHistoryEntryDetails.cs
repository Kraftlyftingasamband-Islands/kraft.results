namespace KRAFT.Results.Contracts.Athletes;

// The stamps are null on entries stored before they were kept; Changed is null while never changed.
public sealed record class AthleteClubHistoryEntryDetails(
    int ClubHistoryEntryId,
    int ClubId,
    string Club,
    string? ClubSlug,
    string? ClubShortTitle,
    string? ClubLogoImageFilename,
    DateOnly StartDate,
    bool IsEstimated,
    bool HasBoardExemption,
    int StartYear,
    int? EndYear,
    string? CreatedBy = null,
    DateTime? CreatedOn = null,
    string? ChangedBy = null,
    DateTime? ChangedOn = null,
    ClubEnteredStartDate? ClubEntered = null);
