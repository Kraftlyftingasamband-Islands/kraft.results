namespace KRAFT.Results.Contracts.Meets;

// A registered lifter's best result in the weight class they are listed under. Year is null for a result from the
// 12 months before the meet, and otherwise the year of the earliest meet that reached Value.
public sealed record class MeetRegisteredLifterBestResult(decimal Value, int? Year);
