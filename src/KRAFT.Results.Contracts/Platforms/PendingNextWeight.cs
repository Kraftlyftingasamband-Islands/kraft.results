namespace KRAFT.Results.Contracts.Platforms;

// A lifter marked or skipped at the table whose weight for the next round is not saved yet. LastGood is null after a
// skip; LastWeight and GivenWeight are null when the skipped round had no weight. The next-weight minute runs from
// MarkedAt, the time of the mark or skip.
public sealed record class PendingNextWeight(
    int ParticipationId,
    string Name,
    Discipline Discipline,
    short Round,
    decimal? LastWeight,
    bool? LastGood,
    decimal? GivenWeight,
    DateTime MarkedAt);
