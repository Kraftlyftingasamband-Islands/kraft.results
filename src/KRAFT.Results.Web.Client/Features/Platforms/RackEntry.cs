using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Platforms;

// One lifter on "Statíf": what the server holds, and what each field holds, which stays when a save is refused.
public sealed class RackEntry
{
    internal const string InvalidNumber = "Statíf, öryggi og blokkir eru heilar tölur frá 1 til 99.";
    internal const int MaxNoteLength = 100;

    private static readonly RackSetting[] AllSettings = Enum.GetValues<RackSetting>();

    private readonly Dictionary<RackSetting, Field> _fields;

    internal RackEntry(RackLifter lifter)
    {
        Lifter = lifter;
        _fields = AllSettings.ToDictionary(s => s, s => new Field { Text = TextOf(lifter.Settings, s) });
    }

    // Its settings are those last saved here or read from the server.
    internal RackLifter Lifter { get; private set; }

    // The lifter's saves run one after another, also while another group is shown.
    internal SerialWorkQueue Saves { get; } = new();

    internal SquatRackPosition Position =>
        Enum.TryParse(Text(RackSetting.SquatRackPosition), out SquatRackPosition position) ? position : SquatRackPosition.Straight;

    internal bool LiftOff => Text(RackSetting.BenchLiftOff) == bool.TrueString;

    // A height the loaders cannot do without is missing in a lift the meet contests.
    internal bool LacksSettings(IReadOnlyList<Discipline> contested)
    {
        RackSettings settings = Lifter.Settings;

        return (contested.Contains(Discipline.Squat) && settings.SquatRackHeight is null)
            || (contested.Contains(Discipline.Bench) && (settings.BenchRackHeight is null || settings.BenchSafetyHeight is null));
    }

    internal string Text(RackSetting setting) => _fields[setting].Text;

    internal string? Error(RackSetting setting) => _fields[setting].Error;

    // Takes what the field holds. True, with the settings to send, when it differs from what the server holds or is
    // about to be sent, or when the last save failed.
    internal bool TryChange(RackSetting setting, string text, [NotNullWhen(true)] out RackSettings? settings)
    {
        Field field = _fields[setting];
        field.Text = text;

        if (!TryRead(setting, text, out settings))
        {
            field.Error = InvalidNumber;
            return false;
        }

        field.Error = null;
        string value = TextOf(settings, setting);

        if (!field.Failed && value == (field.Queued ?? TextOf(Lifter.Settings, setting)))
        {
            settings = null;
            return false;
        }

        field.Failed = false;
        field.Queued = value;
        field.Sending++;
        return true;
    }

    // Only the last of the field's saves tells whether the field is saved.
    internal void Complete(RackSetting setting, RackSettings sent, bool saved)
    {
        Field field = _fields[setting];
        field.Sending--;

        if (saved)
        {
            Lifter = Lifter with { Settings = Lifter.Settings.With(setting, sent) };
        }

        if (field.Sending > 0)
        {
            return;
        }

        field.Queued = null;
        field.Failed = !saved;

        if (!saved)
        {
            field.Error ??= PreparationMessages.SaveFailed;
        }
    }

    // Takes over what others saved. A field in focus or with a refused value keeps what is typed in it.
    internal void Refresh(RackLifter lifter, RackSetting? focused)
    {
        Lifter = lifter;

        foreach ((RackSetting setting, Field field) in _fields)
        {
            if (setting != focused && field.Error is null)
            {
                field.Text = TextOf(lifter.Settings, setting);
            }
        }
    }

    private static string TextOf(RackSettings settings, RackSetting setting) => setting switch
    {
        RackSetting.SquatRackHeight => Number(settings.SquatRackHeight),
        RackSetting.SquatRackPosition => settings.SquatRackPosition?.ToString() ?? string.Empty,
        RackSetting.SquatNote => settings.SquatNote ?? string.Empty,
        RackSetting.BenchRackHeight => Number(settings.BenchRackHeight),
        RackSetting.BenchSafetyHeight => Number(settings.BenchSafetyHeight),
        RackSetting.BenchBlocksCm => Number(settings.BenchBlocksCm),
        RackSetting.BenchNote => settings.BenchNote ?? string.Empty,
        _ => settings.BenchLiftOff.ToString(),
    };

    // The setting alone, from what its field holds; an empty field clears it.
    private static bool TryRead(RackSetting setting, string text, [NotNullWhen(true)] out RackSettings? settings)
    {
        string? note = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        int? number = null;
        settings = null;

        if (setting is RackSetting.SquatRackHeight or RackSetting.BenchRackHeight or RackSetting.BenchSafetyHeight or RackSetting.BenchBlocksCm
            && note is not null)
        {
            if (!int.TryParse(note, NumberStyles.None, CultureInfo.InvariantCulture, out int typed) || typed is < 1 or > 99)
            {
                return false;
            }

            number = typed;
        }

        settings = setting switch
        {
            RackSetting.SquatRackHeight => RackSettings.None with { SquatRackHeight = number },
            RackSetting.SquatRackPosition => RackSettings.None with { SquatRackPosition = Enum.TryParse(text, out SquatRackPosition position) ? position : null },
            RackSetting.SquatNote => RackSettings.None with { SquatNote = note },
            RackSetting.BenchRackHeight => RackSettings.None with { BenchRackHeight = number },
            RackSetting.BenchSafetyHeight => RackSettings.None with { BenchSafetyHeight = number },
            RackSetting.BenchBlocksCm => RackSettings.None with { BenchBlocksCm = number },
            RackSetting.BenchNote => RackSettings.None with { BenchNote = note },
            _ => RackSettings.None with { BenchLiftOff = text == bool.TrueString },
        };
        return true;
    }

    private static string Number(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private sealed class Field
    {
        internal string Text { get; set; } = string.Empty;

        internal string? Error { get; set; }

        // The value of the newest save not yet answered.
        internal string? Queued { get; set; }

        internal int Sending { get; set; }

        // The last save failed, so what the server holds is not known.
        internal bool Failed { get; set; }
    }
}
