namespace KRAFT.Results.Contracts.Nominations;

// A lifter's request to be registered. Kennitala is read only when the lifter has none saved.
public sealed record class RequestNominationCommand(string AgeCategorySlug, int WeightCategoryId, string? Kennitala = null);
