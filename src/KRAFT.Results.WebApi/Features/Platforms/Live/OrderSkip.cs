using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// Weight is the round's requested or given weight when it was skipped; null when the lifter had none.
internal sealed record class OrderSkip(int ParticipationId, Discipline Discipline, short Round, decimal? Weight, DateTime SkippedAt);
