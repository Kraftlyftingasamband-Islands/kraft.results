using System.Globalization;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Platforms;

namespace KRAFT.Results.Web.Client.Features.Displays;

// The rack settings as the loaders' screen writes them (DOMAIN.md § Displays). A value not filled in is "–"; bench
// blocks are left out when not given; the deadlift has no settings.
internal static class LoadersText
{
    // The page puts the position's picture beside the item with this label.
    internal const string PositionLabel = "Staða";

    private const string None = "–";
    private const string Rack = "Statíf";
    private const string Safety = "Öryggi";
    private const string Blocks = "Blokkir";

    private static readonly CultureInfo Icelandic = CultureInfo.GetCultureInfo("is-IS");

    // The settings under the current lifter's weight, as heading and value.
    internal static IReadOnlyList<(string Label, string Value)> Settings(RackSettings settings, Discipline discipline)
    {
        ArgumentNullException.ThrowIfNull(settings);

        List<(string Label, string Value)> items = [];

        if (discipline == Discipline.Squat)
        {
            items.Add((Rack, Number(settings.SquatRackHeight)));
            items.Add((PositionLabel, OperatorText.Position(settings.ShownSquatRackPosition)));
        }
        else if (discipline == Discipline.Bench)
        {
            items.Add((Rack, Number(settings.BenchRackHeight)));
            items.Add((Safety, Number(settings.BenchSafetyHeight)));

            if (settings.BenchBlocksCm is int blocks)
            {
                items.Add((Blocks, Centimetres(blocks)));
            }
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
