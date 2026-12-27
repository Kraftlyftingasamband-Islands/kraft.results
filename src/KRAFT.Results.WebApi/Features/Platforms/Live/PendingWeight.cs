using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

internal sealed record class PendingWeight(OrderLifter Lifter, Discipline Discipline, short Round, OrderAttempt Last, decimal GivenWeight, DateTime MarkedAt);
