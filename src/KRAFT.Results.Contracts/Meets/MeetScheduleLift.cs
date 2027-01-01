namespace KRAFT.Results.Contracts.Meets;

// When a group starts one lift. IsEstimate is false only for the session's start, while that start is not an estimate.
public sealed record class MeetScheduleLift(Discipline Lift, DateTime StartsAt, bool IsEstimate);
