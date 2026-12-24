namespace KRAFT.Results.Contracts.Nominations;

public sealed record class ChangeNominationCommand(string AgeCategorySlug, int WeightCategoryId);
