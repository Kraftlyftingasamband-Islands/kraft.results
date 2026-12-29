namespace KRAFT.Results.Contracts.Nominations;

// Options are the classes the lifter may be moved to; CanChange says whether the club may change them today.
// HasParticipation says the lifter has a result in the meet, which keeps the classes from changing for good.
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
    bool HasParticipation,
    IReadOnlyList<NominationAgeCategoryOption> Options,
    NominationMarks Marks);
