using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.WebApi.Features.Platforms;

// A group ("holl") of a meet's lifters who lift together on one platform (DOMAIN.md § Groups and platforms). Shown as
// "Holl {Number}"; the number is the group's order in the meet.
internal sealed class LiftingGroup
{
    // For EF Core
    private LiftingGroup()
    {
    }

    public int LiftingGroupId { get; private set; }

    public int MeetId { get; private set; }

    public int PlatformId { get; private set; }

    public int Number { get; private set; }

    public DayPart DayPart { get; private set; }

    // Icelandic time, which is UTC all year.
    public DateTime? StartsAt { get; private set; }

    public DateTime? WeighInFrom { get; private set; }

    public DateTime? WeighInTo { get; private set; }

    public DateTime? EquipmentCheckFrom { get; private set; }

    public DateTime? EquipmentCheckTo { get; private set; }

    internal GroupTimes Times => new(StartsAt, WeighInFrom, WeighInTo, EquipmentCheckFrom, EquipmentCheckTo);

    // A group with lifters is ready for a public schedule once all its times are set.
    internal bool HasAllTimes => StartsAt is not null && WeighInFrom is not null && WeighInTo is not null && EquipmentCheckFrom is not null && EquipmentCheckTo is not null;

    internal static LiftingGroup Create(int meetId, int platformId, int number) =>
        new() { MeetId = meetId, PlatformId = platformId, Number = number, DayPart = DayPart.First };

    internal void Renumber(int number) => Number = number;

    // Its times were set for the platform's part it leaves, so it gets new suggestions where it goes.
    internal void MoveTo(int platformId, DayPart dayPart)
    {
        if (PlatformId == platformId && DayPart == dayPart)
        {
            return;
        }

        PlatformId = platformId;
        DayPart = dayPart;
        StartsAt = null;
        WeighIn(null, null);
        CheckEquipment(null, null);
    }

    internal void StartAt(DateTime? startsAt) => StartsAt = startsAt;

    internal void WeighIn(DateTime? from, DateTime? to)
    {
        WeighInFrom = from;
        WeighInTo = to;
    }

    internal void CheckEquipment(DateTime? from, DateTime? to)
    {
        EquipmentCheckFrom = from;
        EquipmentCheckTo = to;
    }

    // Fills only the weigh-in and check times not set yet, so a time changed by hand stays.
    internal void SuggestPreparation(PreparationTimes times)
    {
        WeighInFrom ??= times.WeighInFrom;
        WeighInTo ??= times.WeighInTo;
        EquipmentCheckFrom ??= times.EquipmentCheckFrom;
        EquipmentCheckTo ??= times.EquipmentCheckTo;
    }

    internal void ShiftBy(TimeSpan delta)
    {
        ShiftStartBy(delta);
        ShiftPreparationBy(delta);
    }

    internal void ShiftStartBy(TimeSpan delta) => StartsAt += delta;

    internal void ShiftPreparationBy(TimeSpan delta)
    {
        WeighInFrom += delta;
        WeighInTo += delta;
        EquipmentCheckFrom += delta;
        EquipmentCheckTo += delta;
    }
}
