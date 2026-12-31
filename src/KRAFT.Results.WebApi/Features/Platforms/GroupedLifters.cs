namespace KRAFT.Results.WebApi.Features.Platforms;

// A meet's lifters by group, the groups by number, and those without a group. Each list is in lot order, then lifters
// without a lot by name.
internal sealed record class GroupedLifters(IReadOnlyList<GroupedLifters.Group> Groups, IReadOnlyList<PreparationLifterRow> Unplaced)
{
    internal sealed record class Group(int GroupId, int Number, int SessionId, int PlatformNumber, IReadOnlyList<PreparationLifterRow> Lifters);
}
