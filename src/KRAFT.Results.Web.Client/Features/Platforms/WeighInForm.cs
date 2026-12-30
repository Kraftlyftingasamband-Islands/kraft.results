using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Platforms;

// What is typed into one lifter's weigh-in, kept as typed so a refused weigh-in loses nothing.
internal sealed class WeighInForm
{
    internal const string BodyWeightMissing = "Sláðu inn líkamsþyngd.";
    internal const string InvalidWeight = "Þyngd verður að vera tala yfir núlli.";

    private WeighInForm(string athleteSlug, string? registeredClass)
    {
        AthleteSlug = athleteSlug;
        RegisteredClass = registeredClass;
    }

    internal string AthleteSlug { get; }

    internal string? RegisteredClass { get; }

    internal string BodyWeight { get; set; } = string.Empty;

    internal Dictionary<Discipline, string> Openers { get; } = [];

    internal static WeighInForm From(WeighInLifter lifter)
    {
        WeighInForm form = new(lifter.AthleteSlug, lifter.RegisteredClass)
        {
            BodyWeight = lifter.BodyWeight is decimal bodyWeight ? DisplayFormat.BodyWeight(bodyWeight) : string.Empty,
        };

        foreach (Opener opener in lifter.Openers)
        {
            form.Openers[opener.Discipline] = DisplayFormat.AttemptWeight(opener.Weight);
        }

        return form;
    }

    // Only body weight is required; a blank opener is none.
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

        return (new WeighInCommand(bodyWeight, openers), null);
    }
}
