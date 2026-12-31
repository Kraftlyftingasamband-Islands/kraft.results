using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Platforms;

// The opener of each lift a lifter has handed one in for (DOMAIN.md § Requested weight). A weight is refused only when
// it is not above zero; an unlikely one is warned about (OpenerWarnings), and the IPF rules on changing weights belong
// to the table that runs the platform.
internal sealed record class OpeningWeights(IReadOnlyDictionary<Discipline, decimal> ByDiscipline)
{
    internal static Result<OpeningWeights> Create(IReadOnlyList<Opener> openers, IReadOnlyCollection<Discipline> contested)
    {
        Dictionary<Discipline, decimal> byDiscipline = [];

        foreach (Opener opener in openers)
        {
            if (!contested.Contains(opener.Discipline))
            {
                return WeighInErrors.LiftNotContested;
            }

            if (opener.Weight <= 0)
            {
                return WeighInErrors.OpenerMustBePositive;
            }

            if (!byDiscipline.TryAdd(opener.Discipline, opener.Weight))
            {
                return WeighInErrors.DuplicateOpener;
            }
        }

        return new OpeningWeights(byDiscipline);
    }
}
