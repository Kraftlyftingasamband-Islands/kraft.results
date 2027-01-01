using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed class BansChangedEventHandler(CommittedResultCascade cascade) : IDomainEventHandler<BansChangedEvent>
{
    private readonly CommittedResultCascade _cascade = cascade;

    public Task HandleAsync(BansChangedEvent domainEvent, CancellationToken cancellationToken) =>
        _cascade.RunAsync(
            CascadeScope.Athlete(
                domainEvent.AthleteId,
                domainEvent.From,
                domainEvent.To));

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        HandleAsync((BansChangedEvent)domainEvent, cancellationToken);
}
