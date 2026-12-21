namespace KRAFT.Results.Contracts.Athletes;

public sealed record class AthleteDetails(
    string Slug,
    string Name,
    int? YearOfBirth,
    string? Club,
    string? ClubSlug,
    string? ClubShortTitle,
    string? ClubLogoImageFilename,
    string? ProfileImageFilename,
    string? AgeCategory,
    string? LatestWeightCategory);
