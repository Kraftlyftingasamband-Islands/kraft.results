namespace KRAFT.Results.Contracts.Platforms;

// A lifter of the current group on the scoreboard (DOMAIN.md § Displays). AgeClass is the age category's slug in a meet
// that places each age class apart, and null where places are shared across age classes. Total and Place are as stored:
// 0 when the lifter has none.
public sealed record class DisplayRow(
    int ParticipationId,
    int? Lot,
    string Name,
    string Gender,
    string? ClubShort,
    string WeightClass,
    string? AgeClass,
    IReadOnlyList<DisplayRowAttempt> Attempts,
    decimal Total,
    int Place);
