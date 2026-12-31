namespace KRAFT.Results.Contracts.Platforms;

// The weigh-in at /meets/{slug}/weigh-in. Disciplines are the lifts the meet contests, in lift order; Unplaced lists
// lifters without a group ("Án holls"). Sessions are by number, also those without lifters.
public sealed record class MeetWeighIn(
    string MeetTitle,
    IReadOnlyList<Discipline> Disciplines,
    IReadOnlyList<WeighInGroup> Groups,
    IReadOnlyList<WeighInSession> Sessions,
    IReadOnlyList<WeighInLifter> Unplaced);
