namespace KRAFT.Results.Contracts.Athletes;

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
    int? EndYear);
