namespace KRAFT.Results.WebApi.Features.Meets.GetMeetStream;

// The event types of the meet stream. Each carries only the meet slug, never results: viewers read results through
// the meet endpoints, so Meet.WithholdsResultsFrom stays the only rule on who sees them.
internal static class MeetStreamEvent
{
    // Sent at once, so the viewer reads the results it may have missed while it was not connected.
    internal const string Connected = "connected";

    internal const string Changed = "changed";

    // Sent when nothing signalled for a while, to cover changes nothing signals (ExecuteUpdate, ExecuteDelete).
    internal const string Heartbeat = "heartbeat";
}
