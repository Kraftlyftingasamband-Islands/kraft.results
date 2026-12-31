namespace KRAFT.Results.Contracts.Platforms;

// The whole state of a running platform, for /meets/{slug}/platforms/{number} and its stream (DOMAIN.md § Running a
// platform). Position and Current are null once the platform is finished; Current is also null while every lifter
// left in the round has no weight. Next is the rest of the round in order. Clock is set from "Stöng tilbúin" until the
// lift is marked. OtherGroups are the platform's other groups with a lifter, in lifting order. Lifts are the
// meet's lifts, in order. ServerNow lets a screen count the clocks down by the server's time. Wait is set while the platform
// waits for a lift to begin. Undo is null when nothing is left to undo. SessionGroups are the current session's groups on
// this platform with a lifter, by group number; empty once the platform is finished.
public sealed record class PlatformState(
    string MeetSlug,
    string MeetTitle,
    int PlatformNumber,
    PlatformPosition? Position,
    PlatformLifter? Current,
    AttemptClock? Clock,
    IReadOnlyList<PlatformLifter> Next,
    IReadOnlyList<NextRoundWeight> NextRound,
    IReadOnlyList<MissingOpener> MissingOpeners,
    IReadOnlyList<PendingNextWeight> PendingWeights,
    IReadOnlyList<PlatformTableRow> Table,
    IReadOnlyList<PlatformOtherGroup> OtherGroups,
    IReadOnlyList<Discipline> Lifts,
    DateTime ServerNow,
    PlatformWait? Wait,
    PlatformUndoAction? Undo,
    IReadOnlyList<PlatformSessionGroup> SessionGroups);
