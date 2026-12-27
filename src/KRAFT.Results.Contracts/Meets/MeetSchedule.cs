using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Contracts.Meets;

// The meet page's "Dagskrá" (DOMAIN.md § Schedule). PublishedAt is null only for a meet operator or admin reading an
// unpublished schedule. Groups are in group order and hold lifters; Ungrouped lists lifters without a group ("Án holls").
public sealed record class MeetSchedule(
    DateTime? PublishedAt,
    DateTime? UpdatedAt,
    int PlatformCount,
    IReadOnlyList<MeetScheduleGroup> Groups,
    IReadOnlyList<MeetRegisteredLifter> Ungrouped);
