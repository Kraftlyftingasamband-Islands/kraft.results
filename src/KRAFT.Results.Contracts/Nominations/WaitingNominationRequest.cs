namespace KRAFT.Results.Contracts.Nominations;

// A request to be registered that waits on KRAFT, because the lifter's club on the meet date has no admin.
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
    DateOnly AnswerBy);
