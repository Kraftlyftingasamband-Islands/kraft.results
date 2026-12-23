using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed class BodyWeightChangedEventHandler(ParticipationResultCascade cascade) : IDomainEventHandler<BodyWeightChangedEvent>
{
    private readonly ParticipationResultCascade _cascade = cascade;

    public Task HandleAsync(BodyWeightChangedEvent domainEvent, CancellationToken cancellationToken) =>
        _cascade.RunAsync(
            CascadeScope.Participation(domainEvent.ParticipationId).AlsoVacating(domainEvent.Previous),
            cancellationToken);

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        HandleAsync((BodyWeightChangedEvent)domainEvent, cancellationToken);
}
