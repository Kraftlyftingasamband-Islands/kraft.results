namespace KRAFT.Results.Contracts.Nominations;

public sealed record class RegisteredLifter(
    int NominationId,
    string AthleteSlug,
    string Name,
    int? BirthYear,
    string AgeCategorySlug,
    string AgeCategory,
    string WeightCategory);
