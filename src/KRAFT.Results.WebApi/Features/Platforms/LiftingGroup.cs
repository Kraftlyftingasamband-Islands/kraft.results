namespace KRAFT.Results.WebApi.Features.Platforms;

// A group ("holl") of a meet's lifters who lift together on one platform (DOMAIN.md § Groups and platforms). Shown as
// "Holl {Number}"; the number is the group's order in the meet, session by session.
internal sealed class LiftingGroup
{
    // For EF Core
    private LiftingGroup()
    {
    }

    public int LiftingGroupId { get; private set; }

    public int MeetId { get; private set; }

    public int PlatformId { get; private set; }

    public int LiftingSessionId { get; private set; }

    // Loaded only with the meet's sessions (MeetSessions); reads go by LiftingSessionId.
    public LiftingSession Session { get; private set; } = null!;

    public int Number { get; private set; }

    internal static LiftingGroup Create(int platformId, LiftingSession session, int number) =>
        new() { MeetId = session.MeetId, PlatformId = platformId, Session = session, Number = number };

    internal void Renumber(int number) => Number = number;

    internal void MoveTo(int platformId, LiftingSession session)
    {
        PlatformId = platformId;
        Session = session;
    }
}
