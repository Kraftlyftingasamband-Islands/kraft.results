using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed class ParticipationDetailsChangedEventHandler(CommittedResultCascade cascade) : IDomainEventHandler<ParticipationDetailsChangedEvent>
{
    private readonly CommittedResultCascade _cascade = cascade;

    public Task HandleAsync(ParticipationDetailsChangedEvent domainEvent, CancellationToken cancellationToken) =>
        _cascade.RunAsync(
            CascadeScope.Participation(domainEvent.ParticipationId).AlsoVacating(domainEvent.Previous));

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        HandleAsync((ParticipationDetailsChangedEvent)domainEvent, cancellationToken);
}
