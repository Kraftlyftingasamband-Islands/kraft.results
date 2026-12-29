using System.Globalization;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Platforms;

// What is typed into one lifter's weigh-in, kept as typed so a refused weigh-in loses nothing.
internal sealed class WeighInForm
{
    internal const string BodyWeightMissing = "Sláðu inn líkamsþyngd.";
    internal const string InvalidWeight = "Þyngd verður að vera tala yfir núlli.";
    internal const string InvalidSetting = "Statíf, öryggi og blokkir eru heilar tölur frá 1 til 99.";

    private WeighInForm(string athleteSlug, string? registeredClass)
    {
        AthleteSlug = athleteSlug;
        RegisteredClass = registeredClass;
    }

    internal string AthleteSlug { get; }

    internal string? RegisteredClass { get; }

    internal string BodyWeight { get; set; } = string.Empty;

    internal Dictionary<Discipline, string> Openers { get; } = [];

    internal string SquatRackHeight { get; set; } = string.Empty;

    internal string SquatRackPosition { get; set; } = string.Empty;

    internal string SquatNote { get; set; } = string.Empty;

    internal string BenchRackHeight { get; set; } = string.Empty;

    internal string BenchSafetyHeight { get; set; } = string.Empty;

    internal string BenchBlocksCm { get; set; } = string.Empty;

    internal string BenchNote { get; set; } = string.Empty;

    internal static WeighInForm From(WeighInLifter lifter)
    {
        RackSettings settings = lifter.Settings;
        WeighInForm form = new(lifter.AthleteSlug, lifter.RegisteredClass)
        {
            BodyWeight = lifter.BodyWeight is decimal bodyWeight ? DisplayFormat.BodyWeight(bodyWeight) : string.Empty,
            SquatRackHeight = Text(settings.SquatRackHeight),
            SquatRackPosition = (settings.SquatRackPosition ?? Contracts.Platforms.SquatRackPosition.Straight).ToString(),
            SquatNote = settings.SquatNote ?? string.Empty,
            BenchRackHeight = Text(settings.BenchRackHeight),
            BenchSafetyHeight = Text(settings.BenchSafetyHeight),
            BenchBlocksCm = Text(settings.BenchBlocksCm),
            BenchNote = settings.BenchNote ?? string.Empty,
        };

        foreach (Opener opener in lifter.Openers)
        {
            form.Openers[opener.Discipline] = DisplayFormat.AttemptWeight(opener.Weight);
        }

        return form;
    }

    // Only body weight is required; a blank opener or setting is none. Settings of a lift the meet does not contest are left out.
    internal (WeighInCommand? Command, string? Problem) ToCommand(IReadOnlyList<Discipline> contested)
    {
        if (string.IsNullOrWhiteSpace(BodyWeight))
        {
            return (null, BodyWeightMissing);
        }

        if (!DisplayFormat.TryParseWeight(BodyWeight, out decimal bodyWeight) || bodyWeight <= 0)
        {
            return (null, InvalidWeight);
        }

        List<Opener> openers = [];

        foreach (Discipline discipline in contested)
        {
            string typed = Openers.GetValueOrDefault(discipline) ?? string.Empty;

            if (string.IsNullOrWhiteSpace(typed))
            {
                continue;
            }

            if (!DisplayFormat.TryParseWeight(typed, out decimal weight) || weight <= 0)
            {
                return (null, InvalidWeight);
            }

            openers.Add(new Opener(discipline, weight));
        }

        bool squat = contested.Contains(Discipline.Squat);
        bool bench = contested.Contains(Discipline.Bench);
        List<string> numbers = [];

        if (squat)
        {
            numbers.Add(SquatRackHeight);
        }

        if (bench)
        {
            numbers.AddRange([BenchRackHeight, BenchSafetyHeight, BenchBlocksCm]);
        }

        if (numbers.Any(n => !string.IsNullOrWhiteSpace(n) && Number(n) is null))
        {
            return (null, InvalidSetting);
        }

        RackSettings settings = new(
            squat ? Number(SquatRackHeight) : null,
            squat && Enum.TryParse(SquatRackPosition, out SquatRackPosition position) ? position : null,
            squat ? Note(SquatNote) : null,
            bench ? Number(BenchRackHeight) : null,
            bench ? Number(BenchSafetyHeight) : null,
            bench ? Number(BenchBlocksCm) : null,
            bench ? Note(BenchNote) : null);

        return (new WeighInCommand(bodyWeight, openers, settings), null);
    }

    private static string Text(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static int? Number(string typed) =>
        int.TryParse(typed.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value is >= 1 and <= 99 ? value : null;

    private static string? Note(string typed) => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();
}
