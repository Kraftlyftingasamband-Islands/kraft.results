using KRAFT.Results.WebApi.Features.Meets.GetMeetStream;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// Tells the open platform streams of a meet that a committed change may have moved a platform. Kept apart from the
// meet signal because a platform stream sends each change at once, with no merge window. In-process only, so it
// assumes one API instance (docs/adr/0008-live-updates-over-server-sent-events.md).
internal sealed class PlatformChangeSignal
{
    private readonly MeetChangeSignal _signal = new();

    internal MeetChangeSubscription Subscribe(int meetId) => _signal.Subscribe(meetId);

    internal void Raise(int meetId) => _signal.Raise(meetId);

    internal void RaiseAll() => _signal.RaiseAll();
}
