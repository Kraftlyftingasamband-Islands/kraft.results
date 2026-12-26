using KRAFT.Results.WebApi.Features.Meets.GetMeetStream;

namespace KRAFT.Results.WebApi.Features.Records.ComputeRecords;

internal sealed class RecordComputationWorker(
    RecordComputationChannel channel,
    MeetChangeSignal meetChangeSignal,
    IServiceScopeFactory serviceScopeFactory,
    TimeProvider timeProvider,
    ILogger<RecordComputationWorker> logger) : BackgroundService
{
    // Retries stay inside the single reader so rebuilds keep their order (docs/adr/0004).
    private static readonly TimeSpan[] RetryWaits =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(25),
    ];

    private readonly RecordComputationChannel _channel = channel;
    private readonly MeetChangeSignal _meetChangeSignal = meetChangeSignal;
    private readonly IServiceScopeFactory _serviceScopeFactory = serviceScopeFactory;
    private readonly TimeProvider _timeProvider = timeProvider;
    private readonly ILogger<RecordComputationWorker> _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Record computation worker started");

        await foreach (IReadOnlyCollection<SlotKey> slots in _channel.ReadAllAsync(stoppingToken))
        {
            try
            {
                await RebuildWithRetriesAsync(slots, stoppingToken);
            }
            finally
            {
                _channel.SignalItemCompleted();
            }
        }

        _logger.LogInformation("Record computation worker stopped");
    }

    private async Task RebuildWithRetriesAsync(IReadOnlyCollection<SlotKey> slots, CancellationToken stoppingToken)
    {
        for (int retry = 0; retry <= RetryWaits.Length; retry++)
        {
            if (retry > 0)
            {
                await Task.Delay(RetryWaits[retry - 1], _timeProvider, stoppingToken);
            }

            try
            {
                await RebuildAsync(slots, stoppingToken);

                // Record slots do not map to a meet, so every open meet stream is told about the new record marks.
                _meetChangeSignal.RaiseAll();
                return;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
#pragma warning disable CA1031 // Record rebuild failure must not crash the worker
            catch (Exception ex) when (retry < RetryWaits.Length)
            {
                _logger.LogWarning(
                    ex,
                    "Try {TryNumber} to rebuild {SlotCount} record slots failed; retrying in {RetryWait}",
                    retry + 1,
                    slots.Count,
                    RetryWaits[retry]);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to rebuild {SlotCount} record slots after {TryCount} tries",
                    slots.Count,
                    retry + 1);
            }
#pragma warning restore CA1031
        }
    }

    // A new scope per try, so a DbContext an earlier failure left dirty is never reused.
    private async Task RebuildAsync(IReadOnlyCollection<SlotKey> slots, CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Rebuilding {SlotCount} record slots",
            slots.Count);

        using IServiceScope scope = _serviceScopeFactory.CreateScope();
        RecordComputationService service =
            scope.ServiceProvider.GetRequiredService<RecordComputationService>();

        await service.RebuildSlotsAsync(slots, stoppingToken);
    }
}
