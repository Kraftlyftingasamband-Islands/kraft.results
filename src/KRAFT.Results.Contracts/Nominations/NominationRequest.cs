namespace KRAFT.Results.Contracts.Nominations;

// A lifter's waiting request on the registration page. ClubTitle is the lifter's club on the meet date.
// Options are the classes the club may approve the lifter in.
public sealed record class NominationRequest(
    int NominationId,
    string AthleteSlug,
    string Name,
    int? BirthYear,
    string? ClubTitle,
    DateOnly RequestedOn,
    string AgeCategorySlug,
    string AgeCategory,
    int WeightCategoryId,
    string WeightCategory,
    IReadOnlyList<NominationAgeCategoryOption> Options);
