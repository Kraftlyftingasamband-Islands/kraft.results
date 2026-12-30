using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Platforms;

// What is typed into one lifter's weigh-in, kept as typed so a refused weigh-in loses nothing.
internal sealed class WeighInForm
{
    internal const string BodyWeightMissing = "Sláðu inn líkamsþyngd.";
    internal const string InvalidWeight = "Þyngd verður að vera tala yfir núlli.";

    private readonly Dictionary<Discipline, string> _openers = [];
    private string _bodyWeight = string.Empty;

    private WeighInForm(WeighInLifter lifter)
    {
        AthleteSlug = lifter.AthleteSlug;
        RegisteredClass = lifter.RegisteredClass;
        WasWeighed = lifter.ParticipationId is not null;
    }

    internal string AthleteSlug { get; }

    internal string? RegisteredClass { get; }

    internal bool WasWeighed { get; }

    internal static WeighInForm From(WeighInLifter lifter)
    {
        WeighInForm form = new(lifter)
        {
            _bodyWeight = lifter.BodyWeight is decimal bodyWeight ? DisplayFormat.BodyWeight(bodyWeight) : string.Empty,
        };

        foreach (Opener opener in lifter.Openers)
        {
            form._openers[opener.Discipline] = DisplayFormat.AttemptWeight(opener.Weight);
        }

        return form;
    }

    internal string Text(WeighInField field) =>
        field.Lift is Discipline lift ? _openers.GetValueOrDefault(lift) ?? string.Empty : _bodyWeight;

    internal void Type(WeighInField field, string text)
    {
        if (field.Lift is Discipline lift)
        {
            _openers[lift] = text;
        }
        else
        {
            _bodyWeight = text;
        }
    }

    // Only body weight is required; a blank opener is none.
    internal (WeighInCommand? Command, WeighInProblem? Problem) ToCommand(IReadOnlyList<Discipline> contested)
    {
        if (string.IsNullOrWhiteSpace(_bodyWeight))
        {
            return (null, new WeighInProblem(BodyWeightMissing, WeighInField.BodyWeight));
        }

        if (!DisplayFormat.TryParseWeight(_bodyWeight, out decimal bodyWeight) || bodyWeight <= 0)
        {
            return (null, new WeighInProblem(InvalidWeight, WeighInField.BodyWeight));
        }

        List<Opener> openers = [];

        foreach (Discipline discipline in contested)
        {
            string typed = Text(new WeighInField(discipline));

            if (string.IsNullOrWhiteSpace(typed))
            {
                continue;
            }

            if (!DisplayFormat.TryParseWeight(typed, out decimal weight) || weight <= 0)
            {
                return (null, new WeighInProblem(InvalidWeight, new WeighInField(discipline)));
            }

            openers.Add(new Opener(discipline, weight));
        }

        return (new WeighInCommand(bodyWeight, openers), null);
    }
}
