namespace KRAFT.Results.Contracts.Platforms;

// What the venue's displays of a platform show, read by the platform's display key (DOMAIN.md § Displays). Current
// and Next are null once the platform is finished. IsWaiting: the current group has not started its lift yet, so the
// screen shows the lifter without a clock. Clock is set from "Stöng tilbúin" until the lift is marked. LastMark is the
// newest judged attempt on the platform. Warmup is null once the platform is finished. ServerNow lets a screen count the
// clock down by the server's time. Upcoming is up to two lifters after the current one, in order; the first is Next.
// Rows are the current group's lifters, grouped by ranking group and ordered by place; empty when no group is lifting.
// Wait is set while the platform waits for a lift to begin; Current is then the lifter who goes first.
public sealed record class DisplayState(
    string MeetTitle,
    int PlatformNumber,
    DisplayLifter? Current,
    bool IsWaiting,
    AttemptClock? Clock,
    DisplayNextLifter? Next,
    DisplayMark? LastMark,
    DisplayWarmup? Warmup,
    DateTime ServerNow,
    IReadOnlyList<DisplayUpcomingLifter> Upcoming,
    IReadOnlyList<Discipline> Disciplines,
    bool CalcPlaces,
    IReadOnlyList<DisplayRow> Rows,
    PlatformWait? Wait);
