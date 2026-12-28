namespace KRAFT.Results.Contracts.Platforms;

// A judged attempt, with the lifter as the display shows them after the mark.
public sealed record class DisplayMark(DisplayLifter Lifter, bool Good, DateTime JudgedAt);
