using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

internal sealed record class LiftSlot(int ParticipationId, Discipline Discipline, short Round);
