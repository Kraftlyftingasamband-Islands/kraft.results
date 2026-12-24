namespace KRAFT.Results.Contracts.Nominations;

public sealed record class CreateNominationCommand(string AthleteSlug, string AgeCategorySlug, int WeightCategoryId);
