using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed record class BodyWeightChangedEvent(int ParticipationId, RankingGroup Previous) : IDomainEvent;
