using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Platforms;

// A lifter's rack settings, checked (DOMAIN.md § Rack settings). Only lifts the meet contests take settings; deadlift has none.
internal sealed record class LifterRackSettings(
    RackSettingNumber? SquatRackHeight,
    SquatRackPosition? SquatRackPosition,
    RackNote? SquatNote,
    RackSettingNumber? BenchRackHeight,
    RackSettingNumber? BenchSafetyHeight,
    RackSettingNumber? BenchBlocksCm,
    RackNote? BenchNote,
    bool BenchLiftOff)
{
    // A lift-off is the default every lifter has, so only "Nei" counts as a bench setting.
    internal static Result<LifterRackSettings> Create(RackSettings settings, IReadOnlyCollection<Discipline> contested)
    {
        bool hasSquat = settings.SquatRackHeight is not null || settings.SquatRackPosition is not null || !string.IsNullOrWhiteSpace(settings.SquatNote);
        bool hasBench = settings.BenchRackHeight is not null
            || settings.BenchSafetyHeight is not null
            || settings.BenchBlocksCm is not null
            || !string.IsNullOrWhiteSpace(settings.BenchNote)
            || !settings.BenchLiftOff;

        if ((hasSquat && !contested.Contains(Discipline.Squat)) || (hasBench && !contested.Contains(Discipline.Bench)))
        {
            return WeighInErrors.LiftNotContested;
        }

        if (settings.SquatRackPosition is SquatRackPosition position && !Enum.IsDefined(position))
        {
            return WeighInErrors.RackPositionUnknown;
        }

        int?[] numbers = [settings.SquatRackHeight, settings.BenchRackHeight, settings.BenchSafetyHeight, settings.BenchBlocksCm];

        if (numbers.Any(n => n is int value && RackSettingNumber.Create(value).IsFailure))
        {
            return WeighInErrors.RackSettingOutOfRange;
        }

        string?[] notes = [settings.SquatNote, settings.BenchNote];

        if (notes.Any(n => !string.IsNullOrWhiteSpace(n) && RackNote.Create(n).IsFailure))
        {
            return WeighInErrors.NoteTooLong;
        }

        return new LifterRackSettings(
            Number(settings.SquatRackHeight),
            settings.SquatRackPosition,
            Note(settings.SquatNote),
            Number(settings.BenchRackHeight),
            Number(settings.BenchSafetyHeight),
            Number(settings.BenchBlocksCm),
            Note(settings.BenchNote),
            settings.BenchLiftOff);
    }

    // Settings already saved on a registration or a participation, taken as they are: the meet's lifts may have changed
    // since they were checked.
    internal static LifterRackSettings FromStored(RackSettings stored) =>
        new(
            stored.SquatRackHeight is int squatHeight ? RackSettingNumber.FromStored(squatHeight) : null,
            stored.SquatRackPosition,
            stored.SquatNote is string squatNote ? RackNote.FromStored(squatNote) : null,
            stored.BenchRackHeight is int benchHeight ? RackSettingNumber.FromStored(benchHeight) : null,
            stored.BenchSafetyHeight is int safetyHeight ? RackSettingNumber.FromStored(safetyHeight) : null,
            stored.BenchBlocksCm is int blocks ? RackSettingNumber.FromStored(blocks) : null,
            stored.BenchNote is string benchNote ? RackNote.FromStored(benchNote) : null,
            stored.BenchLiftOff);

    // These settings with the one named taken from the other.
    internal LifterRackSettings With(RackSetting setting, LifterRackSettings other) => setting switch
    {
        RackSetting.SquatRackHeight => this with { SquatRackHeight = other.SquatRackHeight },
        RackSetting.SquatRackPosition => this with { SquatRackPosition = other.SquatRackPosition },
        RackSetting.SquatNote => this with { SquatNote = other.SquatNote },
        RackSetting.BenchRackHeight => this with { BenchRackHeight = other.BenchRackHeight },
        RackSetting.BenchSafetyHeight => this with { BenchSafetyHeight = other.BenchSafetyHeight },
        RackSetting.BenchBlocksCm => this with { BenchBlocksCm = other.BenchBlocksCm },
        RackSetting.BenchNote => this with { BenchNote = other.BenchNote },
        RackSetting.BenchLiftOff => this with { BenchLiftOff = other.BenchLiftOff },
        _ => throw new ArgumentOutOfRangeException(nameof(setting), setting, "Unknown rack setting."),
    };

    // Called once the values are known to be valid.
    private static RackSettingNumber? Number(int? value) => value is int number ? RackSettingNumber.Create(number).FromResult() : null;

    private static RackNote? Note(string? value) => string.IsNullOrWhiteSpace(value) ? null : RackNote.Create(value).FromResult();
}
