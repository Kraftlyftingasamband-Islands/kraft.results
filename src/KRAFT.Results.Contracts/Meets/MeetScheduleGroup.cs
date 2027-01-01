namespace KRAFT.Results.Contracts.Meets;

// Description names the group's classes, as in "Allar konur og karlar 66–74 kg". Lifts holds the lifts the group has yet
// to begin, in lifting order, and is empty when there are no times to show.
public sealed record class MeetScheduleGroup(
    int Number,
    int PlatformNumber,
    string Description,
    IReadOnlyList<MeetScheduleLift> Lifts,
    IReadOnlyList<MeetRegisteredLifter> Lifters);
