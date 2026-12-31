namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// The starts a platform's displays read: that of the session the platform waits for, and that of the next group's session
// when it is a later one of the same day.
internal sealed record class DisplayStarts(SessionStart? Awaited, SessionStart? NextGroup);
