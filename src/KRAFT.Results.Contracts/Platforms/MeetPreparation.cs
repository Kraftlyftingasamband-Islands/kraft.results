namespace KRAFT.Results.Contracts.Platforms;

// "Holl og tímar" at /meets/{slug}/prepare. Sessions are in lifting order; Unplaced lists lifters without a group
// ("Án holls"). Days are the meet's days. SchedulePublishedAt is null while the schedule is not public; ExpectedEnd, the
// latest of the sessions', is null until a session has a weigh-in start.
public sealed record class MeetPreparation(
    string MeetSlug,
    string MeetTitle,
    bool IsRegistrationOpen,
    DateOnly? RegistrationClosesOn,
    int MaxGroupSize,
    bool HasDrawnLots,
    bool CanDrawLots,
    IReadOnlyList<PreparationPlatform> Platforms,
    IReadOnlyList<PreparationSession> Sessions,
    IReadOnlyList<PreparationLifter> Unplaced,
    IReadOnlyList<DateOnly> Days,
    DateTime? SchedulePublishedAt,
    DateTime? ScheduleUpdatedAt,
    DateTime? ExpectedEnd);
