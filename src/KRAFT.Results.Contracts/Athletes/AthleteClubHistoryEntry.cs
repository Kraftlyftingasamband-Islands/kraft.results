namespace KRAFT.Results.Contracts.Athletes;

public sealed record class AthleteClubHistoryEntry(
    string Club,
    string ClubSlug,
    string ClubShortTitle,
    string? ClubLogoImageFilename,
    int StartYear,
    int? EndYear);
