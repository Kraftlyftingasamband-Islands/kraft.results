namespace KRAFT.Results.Contracts.Athletes;

// A club entered the start date of a club history entry; only global admins see it. PreviousStartDate is the date
// before the club's first change, null when the club entered the entry itself.
public sealed record class ClubEnteredStartDate(
    string EnteredBy,
    DateTime EnteredOn,
    DateOnly StartDate,
    DateOnly? PreviousStartDate);
