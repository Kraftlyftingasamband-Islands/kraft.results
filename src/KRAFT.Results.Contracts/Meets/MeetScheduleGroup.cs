namespace KRAFT.Results.Contracts.Meets;

// Description names the group's classes, as in "Allar konur og karlar 66–74 kg". EstimatedStart is null for the first
// group on its platform in the session, and while the session has no weigh-in start.
public sealed record class MeetScheduleGroup(
    int Number,
    int PlatformNumber,
    string Description,
    DateTime? EstimatedStart,
    IReadOnlyList<MeetRegisteredLifter> Lifters);
