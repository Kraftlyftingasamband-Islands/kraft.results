using System.Globalization;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Platforms;

namespace KRAFT.Results.Web.Client.Features.Displays;

// The rack settings as the loaders' screen writes them (DOMAIN.md § Displays). A value not filled in is "–"; bench
// blocks are left out when not given; the lift-off is always "Já" or "Nei"; the deadlift has no settings.
internal static class LoadersText
{
    // The page puts the position's picture beside the item with this label.
    internal const string PositionLabel = "Staða";

    private const string None = "–";
    private const string Rack = "Statíf";
    private const string Safety = "Öryggi";
    private const string Blocks = "Blokkir";
    private const string LiftOff = "Ályfting";

    private static readonly CultureInfo Icelandic = CultureInfo.GetCultureInfo("is-IS");

    // The settings under the current lifter's weight.
    internal static IReadOnlyList<LoaderSetting> Settings(RackSettings settings, Discipline discipline)
    {
        ArgumentNullException.ThrowIfNull(settings);

        List<LoaderSetting> items = [];

        if (discipline == Discipline.Squat)
        {
            items.Add(new(Rack, Number(settings.SquatRackHeight)));
            items.Add(new(PositionLabel, OperatorText.Position(settings.ShownSquatRackPosition)));
        }
        else if (discipline == Discipline.Bench)
        {
            items.Add(new(Rack, Number(settings.BenchRackHeight)));
            items.Add(new(Safety, Number(settings.BenchSafetyHeight)));

            if (settings.BenchBlocksCm is int blocks)
            {
                items.Add(new(Blocks, Centimetres(blocks)));
            }

            items.Add(new(LiftOff, OperatorText.LiftOff(settings.BenchLiftOff), StandsOut: !settings.BenchLiftOff));
        }

        return items;
    }

    // The lift's note, or null when there is none to show.
    internal static string? Note(RackSettings settings, Discipline discipline)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string? note = discipline switch
        {
            Discipline.Squat => settings.SquatNote,
            Discipline.Bench => settings.BenchNote,
            _ => null,
        };

        return string.IsNullOrWhiteSpace(note) ? null : note;
    }

    // An upcoming lifter's settings on one line, such as "Statíf 12, vinstri inn" or "Statíf 8, öryggi 4".
    // It leaves out a bench press without a lift-off, which NoLiftOff gives.
    internal static string Line(RackSettings settings, Discipline discipline)
    {
        ArgumentNullException.ThrowIfNull(settings);

        List<string> parts = [];

        if (discipline == Discipline.Squat)
        {
            parts.Add($"{Rack} {Number(settings.SquatRackHeight)}");

            if (settings.ShownSquatRackPosition is not null)
            {
                parts.Add(OperatorText.Position(settings.ShownSquatRackPosition).ToLower(Icelandic));
            }
        }
        else if (discipline == Discipline.Bench)
        {
            parts.Add($"{Rack} {Number(settings.BenchRackHeight)}");
            parts.Add($"{Safety.ToLower(Icelandic)} {Number(settings.BenchSafetyHeight)}");

            if (settings.BenchBlocksCm is int blocks)
            {
                parts.Add($"{Blocks.ToLower(Icelandic)} {Centimetres(blocks)}");
            }
        }

        return string.Join(", ", parts);
    }

    // "ályfting: nei" for an upcoming lifter who lifts the bar out alone in the bench press; null for everyone else.
    internal static string? NoLiftOff(RackSettings settings, Discipline discipline)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return discipline == Discipline.Bench && !settings.BenchLiftOff
            ? $"{LiftOff}: {OperatorText.LiftOff(false)}".ToLower(Icelandic)
            : null;
    }

    // Smaller type for longer names, so a name of up to 40 characters stays on one line.
    internal static string NameSize(string name) => name.Length switch
    {
        > 30 => "ld-name--l",
        > 22 => "ld-name--m",
        > 18 => "ld-name--s",
        _ => string.Empty,
    };

    private static string Number(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? None;

    // A no-break space keeps the number and its unit together.
    private static string Centimetres(int value) => $"{value.ToString(CultureInfo.InvariantCulture)}\u00a0cm";
}
