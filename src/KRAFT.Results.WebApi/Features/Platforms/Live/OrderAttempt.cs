using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

internal sealed record class OrderAttempt(int ParticipationId, Discipline Discipline, short Round, decimal Weight, bool Good, DateTime? JudgedAt);
