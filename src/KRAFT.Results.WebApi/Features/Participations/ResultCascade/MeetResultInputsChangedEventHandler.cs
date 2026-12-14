using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed class MeetResultInputsChangedEventHandler(ParticipationResultCascade cascade) : IDomainEventHandler<MeetResultInputsChangedEvent>
{
    private readonly ParticipationResultCascade _cascade = cascade;

    public Task HandleAsync(MeetResultInputsChangedEvent domainEvent, CancellationToken cancellationToken) =>
        _cascade.RunAsync(
            CascadeScope.Meet(domainEvent.MeetId, clearRankings: domainEvent.CalcPlacesTurnedOff),
            cancellationToken);

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        HandleAsync((MeetResultInputsChangedEvent)domainEvent, cancellationToken);
}
