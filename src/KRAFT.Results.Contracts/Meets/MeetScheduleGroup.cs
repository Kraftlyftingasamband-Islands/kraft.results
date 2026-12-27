using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Contracts.Meets;

// Description names the group's classes, as in "Allar konur og karlar 66–74 kg".
public sealed record class MeetScheduleGroup(
    int Number,
    int PlatformNumber,
    DayPart DayPart,
    string Description,
    GroupTimes Times,
    IReadOnlyList<MeetRegisteredLifter> Lifters);
