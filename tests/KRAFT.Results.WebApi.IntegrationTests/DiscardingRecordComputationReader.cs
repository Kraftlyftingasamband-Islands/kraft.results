using KRAFT.Results.WebApi.Features.Records.ComputeRecords;

using Microsoft.Extensions.Hosting;

namespace KRAFT.Results.WebApi.IntegrationTests;

// Stands in for RecordComputationWorker in tests that do not assert records: the bounded
// channel blocks its writers once full, so every slot batch must still be read.
internal sealed class DiscardingRecordComputationReader(RecordComputationChannel channel) : BackgroundService
{
    private readonly RecordComputationChannel _channel = channel;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (IReadOnlyCollection<SlotKey> _ in _channel.ReadAllAsync(stoppingToken))
        {
            _channel.SignalItemCompleted();
        }
    }
}
