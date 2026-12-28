using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

internal sealed record class PlatformClock(
    int? LockedParticipationId,
    Discipline? LockedDiscipline,
    short? LockedRound,
    DateTime? BarReadyAt,
    DateTime? LiftStartedAt);
