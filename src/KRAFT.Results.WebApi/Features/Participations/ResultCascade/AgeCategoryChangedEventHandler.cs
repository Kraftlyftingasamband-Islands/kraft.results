using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed class AgeCategoryChangedEventHandler(ParticipationResultCascade cascade) : IDomainEventHandler<AgeCategoryChangedEvent>
{
    private readonly ParticipationResultCascade _cascade = cascade;

    public Task HandleAsync(AgeCategoryChangedEvent domainEvent, CancellationToken cancellationToken) =>
        _cascade.RunAsync(
            CascadeScope.Participation(domainEvent.ParticipationId).AlsoVacating(domainEvent.Previous),
            cancellationToken);

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        HandleAsync((AgeCategoryChangedEvent)domainEvent, cancellationToken);
}
