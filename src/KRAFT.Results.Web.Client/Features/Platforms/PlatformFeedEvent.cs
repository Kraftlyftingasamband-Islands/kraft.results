using System.Net;

using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Platforms;

// State is set when one arrived; Status when the API refused the stream; neither when the connection was lost.
internal sealed record class PlatformFeedEvent(PlatformState? State, HttpStatusCode? Status, string? Code)
{
    internal static PlatformFeedEvent Received(PlatformState state) => new(state, null, null);

    internal static PlatformFeedEvent Refused(HttpStatusCode status, string? code) => new(null, status, code);

    internal static PlatformFeedEvent Lost() => new(null, null, null);
}
