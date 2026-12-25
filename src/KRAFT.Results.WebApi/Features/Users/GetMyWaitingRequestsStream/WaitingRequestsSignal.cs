using System.Threading.Channels;

namespace KRAFT.Results.WebApi.Features.Users.GetMyWaitingRequestsStream;

// Tells every open waiting-requests stream that a committed change may have moved its numbers. In-process only,
// so it assumes one API instance (docs/adr/0008-live-updates-over-server-sent-events.md).
internal sealed class WaitingRequestsSignal
{
    private readonly Lock _lock = new();
    private readonly List<Channel<bool>> _subscribers = [];

    internal WaitingRequestsSubscription Subscribe()
    {
        // One pending signal is enough: the stream recounts everything anyway.
        Channel<bool> channel = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
        });

        lock (_lock)
        {
            _subscribers.Add(channel);
        }

        return new WaitingRequestsSubscription(channel.Reader, () => Unsubscribe(channel));
    }

    internal void Raise()
    {
        Channel<bool>[] subscribers;

        lock (_lock)
        {
            subscribers = [.. _subscribers];
        }

        foreach (Channel<bool> subscriber in subscribers)
        {
            subscriber.Writer.TryWrite(true);
        }
    }

    private void Unsubscribe(Channel<bool> channel)
    {
        lock (_lock)
        {
            _subscribers.Remove(channel);
        }
    }
}
