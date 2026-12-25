using System.Threading.Channels;

namespace KRAFT.Results.WebApi.Features.Users.GetMyWaitingRequestsStream;

internal sealed class WaitingRequestsSubscription(ChannelReader<bool> reader, Action unsubscribe) : IDisposable
{
    internal ChannelReader<bool> Reader { get; } = reader;

    public void Dispose() => unsubscribe();
}
