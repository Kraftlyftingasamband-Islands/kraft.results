namespace KRAFT.Results.Contracts.Meets;

// The meet page's "Dagskrá" (DOMAIN.md § Schedule). PublishedAt is null only for a meet operator or admin reading an
// unpublished schedule. Sessions are in lifting order and hold lifters; Ungrouped lists lifters without a group ("Án
// holls"). Days are the meet's days.
public sealed record class MeetSchedule(
    DateTime? PublishedAt,
    DateTime? UpdatedAt,
    int PlatformCount,
    IReadOnlyList<DateOnly> Days,
    IReadOnlyList<MeetScheduleSession> Sessions,
    IReadOnlyList<MeetRegisteredLifter> Ungrouped);
