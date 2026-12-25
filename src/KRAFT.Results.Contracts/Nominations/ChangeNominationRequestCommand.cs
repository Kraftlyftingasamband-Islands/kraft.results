namespace KRAFT.Results.Contracts.Nominations;

public sealed record class ChangeNominationRequestCommand(string AgeCategorySlug, int WeightCategoryId);
