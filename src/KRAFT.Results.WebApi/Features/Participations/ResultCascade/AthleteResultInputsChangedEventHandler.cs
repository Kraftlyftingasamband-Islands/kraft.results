using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed class AthleteResultInputsChangedEventHandler(ParticipationResultCascade cascade) : IDomainEventHandler<AthleteResultInputsChangedEvent>
{
    private readonly ParticipationResultCascade _cascade = cascade;

    public Task HandleAsync(AthleteResultInputsChangedEvent domainEvent, CancellationToken cancellationToken) =>
        _cascade.RunAsync(CascadeScope.Athlete(domainEvent.AthleteId), cancellationToken);

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        HandleAsync((AthleteResultInputsChangedEvent)domainEvent, cancellationToken);
}
