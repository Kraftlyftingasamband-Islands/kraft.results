using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;

namespace KRAFT.Results.WebApi.Features.Meets;

internal sealed class CalcPlacesChangedEventHandler(ParticipationResultCascade cascade) : IDomainEventHandler<CalcPlacesChangedEvent>
{
    private readonly ParticipationResultCascade _cascade = cascade;

    public Task HandleAsync(CalcPlacesChangedEvent domainEvent, CancellationToken cancellationToken) =>
        _cascade.RunAsync(
            CascadeScope.Meet(domainEvent.MeetId, clearRankings: !domainEvent.CalcPlaces),
            cancellationToken);

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        HandleAsync((CalcPlacesChangedEvent)domainEvent, cancellationToken);
}
