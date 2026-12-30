namespace KRAFT.Results.Contracts.Platforms;

// The rack settings at /meets/{slug}/racks. Disciplines are the lifts the meet contests, in lift order; Unplaced lists
// lifters without a group ("Án holls").
public sealed record class MeetRacks(
    string MeetTitle,
    IReadOnlyList<Discipline> Disciplines,
    IReadOnlyList<RackGroup> Groups,
    IReadOnlyList<RackLifter> Unplaced);
