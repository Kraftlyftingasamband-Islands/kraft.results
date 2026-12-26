using System.Threading.Channels;

namespace KRAFT.Results.WebApi.Features.Meets.GetMeetStream;

internal sealed class MeetChangeSubscription(ChannelReader<bool> reader, Action unsubscribe) : IDisposable
{
    internal ChannelReader<bool> Reader { get; } = reader;

    public void Dispose() => unsubscribe();
}
