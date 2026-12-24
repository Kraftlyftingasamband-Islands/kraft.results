using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Nominations;

internal sealed record class NominationCheck(
    IReadOnlyList<Error> Refusals,
    DateOnly? JoinedOn,
    DateOnly MemberRequiredFrom,
    IReadOnlyList<string> EligibleAgeCategorySlugs)
{
    internal ClubLifterStatus Status
    {
        get
        {
            if (Refusals.Count == 0)
            {
                return ClubLifterStatus.Registrable;
            }

            bool lacksOnlyKennitala = Refusals.All(r => r == NominationErrors.KennitalaMissing || r == NominationErrors.DateOfBirthMissing);
            return lacksOnlyKennitala ? ClubLifterStatus.LacksKennitala : ClubLifterStatus.Refused;
        }
    }
}
