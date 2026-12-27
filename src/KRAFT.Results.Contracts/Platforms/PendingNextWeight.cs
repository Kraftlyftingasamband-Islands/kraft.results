namespace KRAFT.Results.Contracts.Platforms;

// A lifter marked at the table whose weight for the next round is not saved yet. The next-weight minute runs from MarkedAt.
public sealed record class PendingNextWeight(
    int ParticipationId,
    string Name,
    Discipline Discipline,
    short Round,
    decimal LastWeight,
    bool LastGood,
    decimal GivenWeight,
    DateTime MarkedAt);
