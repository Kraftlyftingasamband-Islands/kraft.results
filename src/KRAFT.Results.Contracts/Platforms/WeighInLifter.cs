namespace KRAFT.Results.Contracts.Platforms;

// ParticipationId and BodyWeight are null until the lifter is weighed in. RegisteredClass is the weight class of the
// lifter's registration, null without one. LockedOpeners are the lifts whose saved opener can no longer be changed here,
// in lift order. StartedPlatform is the number of the lifter's platform once their session has started on it, and null
// before that, without a group and on days the meet is not ongoing.
public sealed record class WeighInLifter(
    string AthleteSlug,
    string Name,
    int? LotNo,
    string ClassLabel,
    string? RegisteredClass,
    int? ParticipationId,
    decimal? BodyWeight,
    IReadOnlyList<Opener> Openers,
    IReadOnlyList<Discipline> LockedOpeners,
    int? StartedPlatform);
