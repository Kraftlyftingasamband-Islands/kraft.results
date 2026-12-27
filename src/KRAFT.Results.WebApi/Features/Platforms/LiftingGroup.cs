using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.WebApi.Features.Platforms;

// A group ("holl") of a meet's lifters who lift together on one platform (DOMAIN.md § Groups and platforms). Shown as
// "Holl {Number}"; the number is the group's order in the meet.
internal sealed class LiftingGroup
{
    // For EF Core
    private LiftingGroup()
    {
    }

    public int LiftingGroupId { get; private set; }

    public int MeetId { get; private set; }

    public int PlatformId { get; private set; }

    public int Number { get; private set; }

    public DayPart DayPart { get; private set; }

    internal static LiftingGroup Create(int meetId, int platformId, int number) =>
        new() { MeetId = meetId, PlatformId = platformId, Number = number, DayPart = DayPart.First };

    internal void Renumber(int number) => Number = number;

    internal void MoveTo(int platformId, DayPart dayPart)
    {
        PlatformId = platformId;
        DayPart = dayPart;
    }
}
