namespace KRAFT.Results.Contracts.Users;

// An answer to the caller as an athlete that the caller has not seen (DOMAIN.md § Registration, "Svör til keppanda").
// The meet fields are set for a registration answer, AthleteSlug for every answer: the caller's own athlete for a
// registration answer, the claimed athlete for a claim answer, whose name AthleteName then holds. Reason is the decline
// or removal reason, AnswerBy the last day the club could have answered a lapsed request.
public sealed record class UnseenAnswer(
    UnseenAnswerKind Kind,
    string? MeetSlug,
    string? MeetTitle,
    DateOnly? StartDate,
    string? AgeCategory,
    string? WeightCategory,
    string? Reason,
    DateOnly? AnswerBy,
    string? AthleteSlug,
    string? AthleteName);
