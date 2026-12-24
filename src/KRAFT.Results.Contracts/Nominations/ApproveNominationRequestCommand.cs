namespace KRAFT.Results.Contracts.Nominations;

// The club may change the age category and weight class the lifter asked for.
public sealed record class ApproveNominationRequestCommand(string AgeCategorySlug, int WeightCategoryId);
