using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed class BanAddedEventHandler(CommittedResultCascade cascade) : IDomainEventHandler<BanAddedEvent>
{
    private readonly CommittedResultCascade _cascade = cascade;

    public Task HandleAsync(BanAddedEvent domainEvent, CancellationToken cancellationToken) =>
        _cascade.RunAsync(
            CascadeScope.Athlete(
                domainEvent.AthleteId,
                DateOnly.FromDateTime(domainEvent.FromDate),
                DateOnly.FromDateTime(domainEvent.ToDate)));

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        HandleAsync((BanAddedEvent)domainEvent, cancellationToken);
}
