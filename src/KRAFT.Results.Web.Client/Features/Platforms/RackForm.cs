using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Platforms;

// The rack fields of the correction dialog for one lift; the other lift's settings stay as they are.
internal sealed class RackForm
{
    internal string? Height { get; set; }

    internal SquatRackPosition Position { get; set; } = SquatRackPosition.Straight;

    internal string? Safety { get; set; }

    internal string? Blocks { get; set; }

    internal bool LiftOff { get; set; } = RackSettings.None.BenchLiftOff;

    internal static RackForm From(RackSettings settings) => new()
    {
        Height = Text(settings.SquatRackHeight),
        Position = settings.SquatRackPosition ?? SquatRackPosition.Straight,
        Safety = Text(settings.BenchSafetyHeight),
        Blocks = Text(settings.BenchBlocksCm),
        LiftOff = settings.BenchLiftOff,
    };

    internal static RackForm ForLift(RackSettings settings, Discipline discipline)
    {
        RackForm form = From(settings);
        form.Height = Text(discipline == Discipline.Bench ? settings.BenchRackHeight : settings.SquatRackHeight);
        return form;
    }

    // The settings that differ. A squat rack position not given counts as Straight, as the form shows it.
    internal static IReadOnlyList<RackSetting> Changed(RackSettings opened, RackSettings settings)
    {
        RackSettings shown = opened with { SquatRackPosition = opened.SquatRackPosition ?? SquatRackPosition.Straight };
        RackSettings current = settings with { SquatRackPosition = settings.SquatRackPosition ?? SquatRackPosition.Straight };
        return [.. Enum.GetValues<RackSetting>().Where(s => shown.With(s, current) != shown)];
    }

    internal bool TryRead(RackSettings original, Discipline discipline, [NotNullWhen(true)] out RackSettings? settings)
    {
        settings = null;

        if (!TryNumber(Height, out int? height) || !TryNumber(Safety, out int? safety) || !TryNumber(Blocks, out int? blocks))
        {
            return false;
        }

        settings = discipline == Discipline.Bench
            ? original with { BenchRackHeight = height, BenchSafetyHeight = safety, BenchBlocksCm = blocks, BenchLiftOff = LiftOff }
            : original with { SquatRackHeight = height, SquatRackPosition = Position };
        return true;
    }

    private static string? Text(int? value) => value?.ToString(CultureInfo.InvariantCulture);

    private static bool TryNumber(string? text, out int? value)
    {
        value = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
        {
            value = number;
            return true;
        }

        return false;
    }
}
