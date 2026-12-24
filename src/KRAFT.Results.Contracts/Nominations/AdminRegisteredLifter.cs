namespace KRAFT.Results.Contracts.Nominations;

// ClubTitle is null when the lifter has no club on the meet date. Kennitala is formatted, null when missing.
// CanChange holds while the lifter has no result in the meet; it also allows removal.
public sealed record class AdminRegisteredLifter(
    int NominationId,
    string AthleteSlug,
    string Name,
    string? ClubTitle,
    string AgeCategorySlug,
    string AgeCategory,
    int WeightCategoryId,
    string WeightCategory,
    string? Kennitala,
    bool CanChange,
    IReadOnlyList<NominationAgeCategoryOption> Options,
    NominationMarks Marks);
