namespace KRAFT.Results.Contracts.Nominations;

public sealed record class NominationAgeCategoryOption(
    string Slug,
    string Title,
    IReadOnlyList<NominationWeightCategoryOption> WeightCategories);
