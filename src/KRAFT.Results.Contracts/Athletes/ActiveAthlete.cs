namespace KRAFT.Results.Contracts.Athletes;

public sealed record class ActiveAthlete(
    string Slug,
    string Name,
    int? YearOfBirth,
    string Gender,
    string? Club,
    string? ClubSlug,
    int ParticipationCount,
    IReadOnlyList<ActiveAthleteWeightCategory> RecentWeightCategories);
