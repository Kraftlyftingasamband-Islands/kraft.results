namespace KRAFT.Results.Contracts.Platforms;

// The "Holl og tímar" part of /meets/{slug}/prepare. Groups are in group order; Unplaced lists lifters without a group
// ("Án holls"). SchedulePublishedAt is null while the schedule is not public; ExpectedEnd is null until a group has a start.
public sealed record class MeetPreparation(
    string MeetSlug,
    string MeetTitle,
    bool IsRegistrationOpen,
    DateOnly? RegistrationClosesOn,
    int MaxGroupSize,
    bool HasDrawnLots,
    bool CanDrawLots,
    IReadOnlyList<PreparationPlatform> Platforms,
    IReadOnlyList<PreparationGroup> Groups,
    IReadOnlyList<PreparationLifter> Unplaced,
    DateOnly StartDate,
    DateTime? SchedulePublishedAt,
    DateTime? ScheduleUpdatedAt,
    DateTime? ExpectedEnd);
