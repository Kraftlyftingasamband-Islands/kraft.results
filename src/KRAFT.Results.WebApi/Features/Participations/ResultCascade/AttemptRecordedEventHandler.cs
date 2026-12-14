using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed class AttemptRecordedEventHandler(ParticipationResultCascade cascade) : IDomainEventHandler<AttemptRecordedEvent>
{
    private readonly ParticipationResultCascade _cascade = cascade;

    public Task HandleAsync(AttemptRecordedEvent domainEvent, CancellationToken cancellationToken) =>
        _cascade.RunAsync(CascadeScope.Participation(domainEvent.ParticipationId), cancellationToken);

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        HandleAsync((AttemptRecordedEvent)domainEvent, cancellationToken);
}
