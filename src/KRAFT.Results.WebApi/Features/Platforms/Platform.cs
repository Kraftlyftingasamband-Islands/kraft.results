using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Platforms.Live;

namespace KRAFT.Results.WebApi.Features.Platforms;

// A platform ("pallur") a meet's groups lift on (DOMAIN.md § Groups and platforms). Shown as "Pallur {Number}".
// While a meet runs it holds the lifter's clock and the lock on the current lifter (DOMAIN.md § Running a platform).
internal sealed class Platform
{
    // For EF Core
    private Platform()
    {
    }

    public int PlatformId { get; private set; }

    public int MeetId { get; private set; }

    public int Number { get; private set; }

    // The lift "Stöng tilbúin" was pressed for; it stays current until marked.
    public int? LockedParticipationId { get; private set; }

    public Discipline? LockedDiscipline { get; private set; }

    public short? LockedRound { get; private set; }

    // The lifter's minute runs from "Stöng tilbúin" until "Lyfta hafin".
    public DateTime? BarReadyAt { get; private set; }

    public DateTime? LiftStartedAt { get; private set; }

    public DateTime? LastActionAt { get; private set; }

    // Gives view-only access to the platform's display state until the meet ends (DOMAIN.md § Displays).
    public PlatformDisplayKey DisplayKey { get; private set; } = null!;

    // Every action on a running platform changes the row, so two at once cannot both pass the current lifter check.
    public byte[] RowVersion { get; private set; } = [];

    internal LiftSlot? Locked =>
        LockedParticipationId is int participationId && LockedDiscipline is Discipline discipline && LockedRound is short round
            ? new LiftSlot(participationId, discipline, round)
            : null;

    // What undo restores of the clock and the lock.
    internal PlatformClock Clock => new(LockedParticipationId, LockedDiscipline, LockedRound, BarReadyAt, LiftStartedAt);

    internal static Platform Create(int meetId, int number) => new() { MeetId = meetId, Number = number, DisplayKey = PlatformDisplayKey.Generate() };

    internal void Renumber(int number) => Number = number;

    // Screens open with the old key stop showing the meet.
    internal void RenewDisplayKey() => DisplayKey = PlatformDisplayKey.Generate();

    internal void BarReady(LiftSlot current, DateTime now)
    {
        LockedParticipationId = current.ParticipationId;
        LockedDiscipline = current.Discipline;
        LockedRound = current.Round;
        BarReadyAt = now;
        LiftStartedAt = null;
        LastActionAt = now;
    }

    internal Result StartLift(LiftSlot current, DateTime now)
    {
        if (Locked != current || BarReadyAt is null || LiftStartedAt is not null)
        {
            return LivePlatformErrors.BarNotReady;
        }

        LiftStartedAt = now;
        LastActionAt = now;
        return Result.Success();
    }

    internal void Marked(DateTime now)
    {
        LockedParticipationId = null;
        LockedDiscipline = null;
        LockedRound = null;
        BarReadyAt = null;
        LiftStartedAt = null;
        LastActionAt = now;
    }

    internal void Touch(DateTime now) => LastActionAt = now;

    internal void Restore(PlatformClock clock, DateTime now)
    {
        LockedParticipationId = clock.LockedParticipationId;
        LockedDiscipline = clock.LockedDiscipline;
        LockedRound = clock.LockedRound;
        BarReadyAt = clock.BarReadyAt;
        LiftStartedAt = clock.LiftStartedAt;
        LastActionAt = now;
    }
}
