using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed class MeetResultInputsChangedEventHandler(CommittedResultCascade cascade) : IDomainEventHandler<MeetResultInputsChangedEvent>
{
    private readonly CommittedResultCascade _cascade = cascade;

    public Task HandleAsync(MeetResultInputsChangedEvent domainEvent, CancellationToken cancellationToken) =>
        _cascade.RunAsync(
            CascadeScope.Meet(domainEvent.MeetId, clearRankings: domainEvent.CalcPlacesTurnedOff));

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        HandleAsync((MeetResultInputsChangedEvent)domainEvent, cancellationToken);
}
