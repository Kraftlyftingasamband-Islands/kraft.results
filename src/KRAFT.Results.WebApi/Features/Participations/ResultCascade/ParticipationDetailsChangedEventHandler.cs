using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed class ParticipationDetailsChangedEventHandler(ParticipationResultCascade cascade) : IDomainEventHandler<ParticipationDetailsChangedEvent>
{
    private readonly ParticipationResultCascade _cascade = cascade;

    public Task HandleAsync(ParticipationDetailsChangedEvent domainEvent, CancellationToken cancellationToken) =>
        _cascade.RunAsync(
            CascadeScope.Participation(domainEvent.ParticipationId).AlsoVacating(domainEvent.Previous),
            cancellationToken);

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        HandleAsync((ParticipationDetailsChangedEvent)domainEvent, cancellationToken);
}
