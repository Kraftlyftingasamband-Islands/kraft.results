namespace KRAFT.Results.Contracts.Platforms;

// A lifter on a display with the three attempts of the lift. IsRecordAttempt: the lift, if good, sets an Icelandic
// record in a slot it counts for (DOMAIN.md § Record cascade). Gender is "m" or "f", for "Næstur" or "Næst".
// Discipline and Settings tell the loaders how to set the racks for the lift.
public sealed record class DisplayLifter(
    string Name,
    string Gender,
    string? Club,
    decimal Weight,
    IReadOnlyList<DisplayAttemptMark> Attempts,
    bool IsRecordAttempt,
    Discipline Discipline,
    RackSettings Settings);
