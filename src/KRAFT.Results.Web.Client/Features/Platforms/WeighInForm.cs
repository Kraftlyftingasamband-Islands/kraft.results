using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Platforms;

// What is typed into one lifter's weigh-in, kept as typed so a refused weigh-in loses nothing.
internal sealed class WeighInForm
{
    internal const string BodyWeightMissing = "Sláðu inn líkamsþyngd.";
    internal const string InvalidWeight = "Þyngd verður að vera tala yfir núlli.";

    private readonly Dictionary<Discipline, string> _openers = [];

    // The saved openers shown as text and left out of the request.
    private Dictionary<Discipline, decimal> _locked = [];
    private string _bodyWeight = string.Empty;

    // The saved weigh-in the next save is compared against.
    private WeighInSeen _seen;

    private WeighInForm(WeighInLifter lifter)
    {
        AthleteSlug = lifter.AthleteSlug;
        RegisteredClass = lifter.RegisteredClass;
        WasWeighed = lifter.ParticipationId is not null;
        _seen = SeenIn(lifter);
    }

    internal string AthleteSlug { get; }

    internal string? RegisteredClass { get; }

    internal bool WasWeighed { get; }

    // The platform whose screen changes the locked openers; null when there is nothing to send anyone there for.
    internal int? OperatorPlatform { get; private set; }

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

        form.Lock(lifter);

        return form;
    }

    internal decimal? LockedOpener(WeighInField field) =>
        field.Lift is Discipline lift && _locked.TryGetValue(lift, out decimal weight) ? weight : null;

    // Takes over what is locked for the lifter as just read, and keeps the rest as typed. An opener locked until now has
    // had no field to type in, so it gets its saved value, and is compared against that from now on.
    internal void Refresh(WeighInLifter lifter)
    {
        List<Discipline> freed = [.. _locked.Keys.Where(lift => !lifter.LockedOpeners.Contains(lift))];

        foreach (Discipline lift in freed)
        {
            _openers[lift] = lifter.Openers.FirstOrDefault(o => o.Discipline == lift) is Opener saved ? DisplayFormat.AttemptWeight(saved.Weight) : string.Empty;
        }

        _seen = _seen with
        {
            Openers = [.. _seen.Openers.Where(o => !freed.Contains(o.Discipline)), .. lifter.Openers.Where(o => freed.Contains(o.Discipline))],
        };

        Lock(lifter);
    }

    // The person has been shown the whole saved weigh-in, so the next save is compared against that one.
    internal void SeeAgain(WeighInLifter lifter) => _seen = SeenIn(lifter);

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

        foreach (Discipline discipline in contested.Where(d => !_locked.ContainsKey(d)))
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

        return (new WeighInCommand(bodyWeight, openers, Seen: _seen), null);
    }

    private static WeighInSeen SeenIn(WeighInLifter lifter) => new(lifter.BodyWeight, lifter.Openers);

    private void Lock(WeighInLifter lifter)
    {
        _locked = lifter.Openers.Where(o => lifter.LockedOpeners.Contains(o.Discipline)).ToDictionary(o => o.Discipline, o => o.Weight);
        OperatorPlatform = _locked.Count > 0 ? lifter.StartedPlatform : null;
    }
}
