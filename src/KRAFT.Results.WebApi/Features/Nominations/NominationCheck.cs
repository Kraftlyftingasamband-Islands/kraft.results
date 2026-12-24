using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Nominations;

internal sealed record class NominationCheck(
    IReadOnlyList<Error> Refusals,
    DateOnly? JoinedOn,
    DateOnly MemberRequiredFrom,
    IReadOnlyList<string> EligibleAgeCategorySlugs)
{
    // KRAFT's competition regulation, article 1, leaves exceptions to the board; it may waive time in a club
    // (which also covers a lifter with no club) and the minimum age, never a ban or the meet's age groups.
    private static readonly Error[] BoardExemptible = [NominationErrors.MembershipTooShort, NominationErrors.TooYoung];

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

    internal bool NeedsBoardExemption => Refusals.Any(BoardExemptible.Contains);

    // A global admin registers a lifter without a kennitala; the registration shows it is missing.
    internal IReadOnlyList<Error> RefusalsForGlobalAdmin(bool hasBoardExemption) =>
        [.. Refusals.Where(r => r != NominationErrors.KennitalaMissing && !(hasBoardExemption && BoardExemptible.Contains(r)))];

    // Why a registered lifter no longer passes the rules; the registration itself is not a reason.
    internal IReadOnlyList<Error> Ineligibility(bool hasBoardExemption) =>
        [.. RefusalsForGlobalAdmin(hasBoardExemption).Where(r => r != NominationErrors.AlreadyRegistered)];
}
