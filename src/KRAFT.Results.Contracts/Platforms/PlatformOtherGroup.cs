namespace KRAFT.Results.Contracts.Platforms;

// A group of the platform other than the one lifting, once it has a marked attempt, so its lifters can still be
// corrected. The rows' attempt cells are for Discipline, the latest lift the group has marked.
public sealed record class PlatformOtherGroup(int GroupNumber, DayPart DayPart, Discipline Discipline, IReadOnlyList<PlatformTableRow> Rows);
