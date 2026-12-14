using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Participations;

namespace KRAFT.Results.WebApi.Features.Records.ComputeRecords;

internal sealed class AttemptRecordedEventHandler(
    RecordSlotResolver slotResolver,
    RecordComputationChannel channel,
    ILogger<AttemptRecordedEventHandler> logger) : IDomainEventHandler<AttemptRecordedEvent>
{
    private readonly RecordSlotResolver _slotResolver = slotResolver;
    private readonly RecordComputationChannel _channel = channel;
    private readonly ILogger<AttemptRecordedEventHandler> _logger = logger;

    public async Task HandleAsync(AttemptRecordedEvent domainEvent, CancellationToken cancellationToken)
    {
        int participationId = domainEvent.Participation.ParticipationId;

        IReadOnlyCollection<SlotKey> slots =
            await _slotResolver.ResolveAffectedSlotsAsync([participationId], cancellationToken);

        _logger.LogInformation(
            "Enqueuing {SlotCount} record slots for attempt {AttemptId} on participation {ParticipationId}",
            slots.Count,
            domainEvent.Attempt.AttemptId,
            participationId);

        await _channel.WriteAsync(slots, cancellationToken);
    }

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent is AttemptRecordedEvent attemptRecordedEvent)
        {
            return HandleAsync(attemptRecordedEvent, cancellationToken);
        }

        return Task.CompletedTask;
    }
}
