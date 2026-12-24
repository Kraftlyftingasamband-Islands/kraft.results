namespace KRAFT.Results.Contracts.Nominations;

// Only a global admin may set HasBoardExemption ("Undanþága stjórnar"); it is kept only when a rule needed it.
public sealed record class CreateNominationCommand(string AthleteSlug, string AgeCategorySlug, int WeightCategoryId, bool HasBoardExemption = false);
