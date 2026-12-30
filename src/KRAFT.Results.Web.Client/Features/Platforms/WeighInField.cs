using KRAFT.Results.Contracts;

namespace KRAFT.Results.Web.Client.Features.Platforms;

// A field of the weigh-in form: the opener of a lift, or body weight when there is no lift.
internal readonly record struct WeighInField(Discipline? Lift)
{
    internal static WeighInField BodyWeight => new(null);

    internal string Name => Lift?.ToString() ?? nameof(BodyWeight);
}
