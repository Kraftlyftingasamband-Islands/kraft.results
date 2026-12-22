namespace KRAFT.Results.Contracts.Athletes;

public sealed record class AthleteSummary(
    string? Slug,
    string Name,
    int? YearOfBirth,
    string? Gender,
    IReadOnlyList<string> EligibleAgeCategorySlugs,
    int ParticipationCount,
    string? Club,
    bool IsActive);
