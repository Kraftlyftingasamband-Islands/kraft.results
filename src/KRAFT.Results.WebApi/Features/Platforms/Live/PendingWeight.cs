using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// The next weight a lifter still owes after a round marked or skipped. LastGood is null after a skip; the weights are
// null when the skipped round had none. MarkedAt is when the round was marked or skipped.
internal sealed record class PendingWeight(
    OrderLifter Lifter,
    Discipline Discipline,
    short Round,
    decimal? LastWeight,
    bool? LastGood,
    decimal? GivenWeight,
    DateTime MarkedAt);
