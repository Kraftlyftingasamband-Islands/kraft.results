namespace KRAFT.Results.Contracts.Platforms;

// ParticipationId and BodyWeight are null until the lifter is weighed in. RegisteredClass is the weight class of the
// lifter's registration, null without one.
public sealed record class WeighInLifter(
    string AthleteSlug,
    string Name,
    int? LotNo,
    string ClassLabel,
    string? RegisteredClass,
    int? ParticipationId,
    decimal? BodyWeight,
    IReadOnlyList<Opener> Openers,
    RackSettings Settings);
