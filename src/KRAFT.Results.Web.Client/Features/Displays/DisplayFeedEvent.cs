using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Displays;

// State is set when one arrived; IsGone when the key no longer works; neither when the connection was lost.
public sealed record class DisplayFeedEvent(DisplayState? State, bool IsGone)
{
    internal static DisplayFeedEvent Received(DisplayState state) => new(state, false);

    internal static DisplayFeedEvent Gone() => new(null, true);

    internal static DisplayFeedEvent Lost() => new(null, false);
}
