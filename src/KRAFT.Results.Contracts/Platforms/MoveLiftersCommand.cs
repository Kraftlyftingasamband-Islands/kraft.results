namespace KRAFT.Results.Contracts.Platforms;

// A null GroupId takes the lifters out of their group.
public sealed record class MoveLiftersCommand(IReadOnlyList<string> AthleteSlugs, int? GroupId);
