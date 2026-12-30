namespace KRAFT.Results.Contracts.Platforms;

// What a platform waits for before the first lift of Lift: the break after the lift before, or the start of a session.
// SessionNumber is null when the meet has one session. AnnouncedStart is set when the session's start has moved later than
// announced, and IsEstimate while it can still move. The wait is over from Until on, and the openers of the session's
// first group are locked after OpenersLockAt.
public sealed record class PlatformWait(
    PlatformWaitKind Kind,
    Discipline Lift,
    int? SessionNumber,
    DateTime Until,
    DateTime OpenersLockAt,
    DateTime? AnnouncedStart,
    bool IsEstimate);
