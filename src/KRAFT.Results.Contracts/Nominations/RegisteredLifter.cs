namespace KRAFT.Results.Contracts.Nominations;

// Options are the classes the lifter may be moved to; CanChange says whether the club may change them today.
public sealed record class RegisteredLifter(
    int NominationId,
    string AthleteSlug,
    string Name,
    int? BirthYear,
    string AgeCategorySlug,
    string AgeCategory,
    int WeightCategoryId,
    string WeightCategory,
    bool CanChange,
    IReadOnlyList<NominationAgeCategoryOption> Options,
    NominationMarks Marks);
