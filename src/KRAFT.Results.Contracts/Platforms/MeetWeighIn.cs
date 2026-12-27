namespace KRAFT.Results.Contracts.Platforms;

// The "Vigtun" part of /meets/{slug}/prepare. Disciplines are the lifts the meet contests, in lift order; Unplaced
// lists lifters without a group ("Án holls").
public sealed record class MeetWeighIn(
    IReadOnlyList<Discipline> Disciplines,
    IReadOnlyList<WeighInGroup> Groups,
    IReadOnlyList<WeighInLifter> Unplaced);
