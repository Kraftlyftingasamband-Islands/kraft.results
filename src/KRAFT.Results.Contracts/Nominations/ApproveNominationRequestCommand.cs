namespace KRAFT.Results.Contracts.Nominations;

// The club may change the age category and weight class the lifter asked for. RequestedAgeCategorySlug and
// RequestedWeightCategoryId are the classes the lifter asked for as the club saw them; when the lifter has changed the
// request since, the approval is refused so the club looks at it again.
public sealed record class ApproveNominationRequestCommand(
    string AgeCategorySlug,
    int WeightCategoryId,
    string RequestedAgeCategorySlug,
    int RequestedWeightCategoryId);
