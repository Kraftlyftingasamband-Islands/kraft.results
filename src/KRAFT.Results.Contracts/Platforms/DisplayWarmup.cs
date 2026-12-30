namespace KRAFT.Results.Contracts.Platforms;

// What the warm-up display shows (DOMAIN.md § Displays). LeftInRound: the lifters after the current one in the round, in
// lifting order. NextRound: the weights in for the next round in rounds 1 and 2, empty in round 3. NextLift: in round 3,
// the current group's openers for its next lift; null otherwise and after the group's last lift. NextGroup: the group
// that lifts next on the platform, null when none does. LiftsLeft counts every lift left before NextGroup starts, the
// current one included. LiftsUntilLock is set while the next group's openers lock by the count of lifts and 3 or fewer
// lifts remain until they do. Openers: while the platform waits, the lifting group's openers for the lift.
// NextGroupStart is set while NextGroup lifts in a later session of the day whose start has moved.
public sealed record class DisplayWarmup(
    int GroupNumber,
    Discipline Discipline,
    short Round,
    IReadOnlyList<WarmupLifter> LeftInRound,
    IReadOnlyList<WarmupWeight> NextRound,
    WarmupOpeners? NextLift,
    WarmupOpeners? NextGroup,
    int LiftsLeft,
    int? LiftsUntilLock,
    bool IsSingleLift,
    WarmupOpeners? Openers,
    WarmupStart? NextGroupStart);
