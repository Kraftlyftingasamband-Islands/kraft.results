namespace KRAFT.Results.Contracts.Platforms;

// A group of the platform other than the one lifting that has a lifter, so its openers can be changed and its lifters
// corrected. The rows' attempt cells are for Discipline, the latest lift the group has marked, or the meet's first lift
// while it has none.
public sealed record class PlatformOtherGroup(int GroupNumber, int SessionNumber, Discipline Discipline, IReadOnlyList<PlatformTableRow> Rows);
