using System.Threading.Channels;

namespace KRAFT.Results.WebApi.Features.Meets.GetMeetStream;

// Tells the open streams of a meet that a committed change may have moved its results. In-process only, so it
// assumes one API instance (docs/adr/0008-live-updates-over-server-sent-events.md).
internal sealed class MeetChangeSignal
{
    private readonly Lock _lock = new();
    private readonly Dictionary<int, List<Channel<bool>>> _subscribers = [];

    internal MeetChangeSubscription Subscribe(int meetId)
    {
        // One pending signal is enough: the viewer fetches everything anyway.
        Channel<bool> channel = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
        });

        lock (_lock)
        {
            if (!_subscribers.TryGetValue(meetId, out List<Channel<bool>>? channels))
            {
                channels = [];
                _subscribers[meetId] = channels;
            }

            channels.Add(channel);
        }

        return new MeetChangeSubscription(channel.Reader, () => Unsubscribe(meetId, channel));
    }

    internal void Raise(int meetId)
    {
        Channel<bool>[] subscribers;

        lock (_lock)
        {
            subscribers = _subscribers.TryGetValue(meetId, out List<Channel<bool>>? channels) ? [.. channels] : [];
        }

        Write(subscribers);
    }

    internal void RaiseAll()
    {
        Channel<bool>[] subscribers;

        lock (_lock)
        {
            subscribers = [.. _subscribers.Values.SelectMany(channels => channels)];
        }

        Write(subscribers);
    }

    private static void Write(Channel<bool>[] subscribers)
    {
        foreach (Channel<bool> subscriber in subscribers)
        {
            subscriber.Writer.TryWrite(true);
        }
    }

    private void Unsubscribe(int meetId, Channel<bool> channel)
    {
        lock (_lock)
        {
            if (!_subscribers.TryGetValue(meetId, out List<Channel<bool>>? channels))
            {
                return;
            }

            channels.Remove(channel);

            if (channels.Count == 0)
            {
                _subscribers.Remove(meetId);
            }
        }
    }
}
