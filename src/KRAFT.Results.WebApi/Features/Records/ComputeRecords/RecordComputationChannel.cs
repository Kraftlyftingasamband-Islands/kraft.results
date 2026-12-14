using System.Threading.Channels;

namespace KRAFT.Results.WebApi.Features.Records.ComputeRecords;

internal sealed class RecordComputationChannel
{
    private const int Capacity = 1000;

    private readonly Channel<IReadOnlyCollection<SlotKey>> _channel = Channel.CreateBounded<IReadOnlyCollection<SlotKey>>(
        new BoundedChannelOptions(Capacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
        });

    private readonly object _lock = new();
    private int _pendingCount;
    private TaskCompletionSource _drainedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal async Task WriteAsync(IReadOnlyCollection<SlotKey> slots, CancellationToken cancellationToken)
    {
        if (slots.Count == 0)
        {
            return;
        }

        lock (_lock)
        {
            _pendingCount++;

            if (_drainedTcs.Task.IsCompleted)
            {
                _drainedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        await _channel.Writer.WriteAsync(slots, cancellationToken);
    }

    internal IAsyncEnumerable<IReadOnlyCollection<SlotKey>> ReadAllAsync(CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAllAsync(cancellationToken);
    }

    internal void SignalItemCompleted()
    {
        lock (_lock)
        {
            if (--_pendingCount == 0)
            {
                _drainedTcs.TrySetResult();
            }
        }
    }

    internal async Task WaitUntilDrainedAsync(CancellationToken cancellationToken)
    {
        TaskCompletionSource tcs;

        lock (_lock)
        {
            if (_pendingCount == 0)
            {
                return;
            }

            tcs = _drainedTcs;
        }

        await tcs.Task.WaitAsync(cancellationToken);
    }
}
