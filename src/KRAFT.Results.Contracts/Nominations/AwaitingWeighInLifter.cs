namespace KRAFT.Results.Contracts.Nominations;

// A registered lifter without a participation, listed under "Bíða vigtunar" on the results entry page. Club is the
// lifter's club on the meet's start date, "Ekkert félag" when none.
public sealed record class AwaitingWeighInLifter(
    string AthleteSlug,
    string Name,
    string AgeCategorySlug,
    string AgeCategory,
    int WeightCategoryId,
    string WeightCategory,
    string Club);
