using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Platforms;

// New values for some of a lifter's rack settings. Only the named ones are checked and changed, so a stored setting that
// would no longer pass, as after a change of the meet's lifts, never blocks a change of another.
internal sealed record class RackSettingsChange
{
    private readonly IReadOnlyCollection<RackSetting> _changed;
    private readonly LifterRackSettings _values;

    private RackSettingsChange(IReadOnlyCollection<RackSetting> changed, LifterRackSettings values)
    {
        _changed = changed;
        _values = values;
    }

    internal static Result<RackSettingsChange> Create(IReadOnlyCollection<RackSetting> changed, RackSettings settings, IReadOnlyCollection<Discipline> contested)
    {
        if (changed.Any(s => !Enum.IsDefined(s)))
        {
            return WeighInErrors.RackSettingUnknown;
        }

        RackSettings named = changed.Aggregate(RackSettings.None, (result, setting) => result.With(setting, settings));
        Result<LifterRackSettings> values = LifterRackSettings.Create(named, contested);

        return values.IsFailure ? values.Error : new RackSettingsChange(changed, values.FromResult());
    }

    internal LifterRackSettings ApplyTo(LifterRackSettings stored) =>
        _changed.Aggregate(stored, (result, setting) => result.With(setting, _values));
}
