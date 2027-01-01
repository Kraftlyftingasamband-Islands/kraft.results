using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Platforms.WeighIn;

// Whether a weigh-in comes from a form that is out of date (DOMAIN.md § Weigh-in). One that is saved already is not: it
// is the same save sent again after its answer was lost.
internal sealed class StaleWeighIn(decimal? savedBodyWeight, IEnumerable<Opener> savedOpeners, IReadOnlyCollection<Discipline> compared)
{
    private const int StoredDecimals = 2;

    private readonly HashSet<Opener> _savedOpeners = Compared(savedOpeners, compared);

    internal bool Refuses(WeighInSeen seen, BodyWeight sentBodyWeight, OpeningWeights sentOpeners) =>
        !IsSaved(seen.BodyWeight, seen.Openers ?? [])
        && !IsSaved(AsStored(sentBodyWeight.Value), sentOpeners.ByDiscipline.Select(o => new Opener(o.Key, AsStored(o.Value))));

    private static HashSet<Opener> Compared(IEnumerable<Opener> openers, IReadOnlyCollection<Discipline> compared) =>
        [.. openers.Where(o => compared.Contains(o.Discipline))];

    // The database rounds a weight to its two decimals, so a third one sent is not in what is saved.
    private static decimal AsStored(decimal weight) => decimal.Round(weight, StoredDecimals, MidpointRounding.AwayFromZero);

    private bool IsSaved(decimal? bodyWeight, IEnumerable<Opener> openers) =>
        bodyWeight == savedBodyWeight && _savedOpeners.SetEquals(Compared(openers, compared));
}
