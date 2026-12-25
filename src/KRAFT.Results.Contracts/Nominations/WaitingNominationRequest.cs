namespace KRAFT.Results.Contracts.Nominations;

// A waiting request answered outside the meet page: on "Mitt félag" by the lifter's club on the meet date, or on
// "Beiðnir" by KRAFT when that club has no admin. Options are the classes the request may be approved in.
public sealed record class WaitingNominationRequest(
    int NominationId,
    string MeetSlug,
    string MeetTitle,
    DateOnly MeetStartDate,
    string AthleteSlug,
    string AthleteName,
    string AgeCategory,
    string WeightCategory,
    string? ClubTitle,
    DateOnly AnswerBy,
    int? BirthYear,
    string AgeCategorySlug,
    int WeightCategoryId,
    IReadOnlyList<NominationAgeCategoryOption> Options);
