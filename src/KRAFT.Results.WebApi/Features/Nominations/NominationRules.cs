using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;

namespace KRAFT.Results.WebApi.Features.Nominations;

// Who may compete, by KRAFT's competition regulation of 11 June 2026, articles 3, 6, 8, 18 and 19
// (DOMAIN.md § Registration). The page and the API both use this, so they never disagree.
internal static class NominationRules
{
    // Turning 13 or younger in the meet's year rules a lifter out.
    private const int YoungestRefusedAge = 13;

    internal static NominationCheck Check(NominationMeet meet, NominationCandidate candidate)
    {
        List<Error> refusals = [];

        DateOnly? joinedOn = JoinedIcelandicClubsOn(candidate.ClubHistory, meet.StartDate);

        if (joinedOn is null || joinedOn > meet.MemberRequiredFrom)
        {
            refusals.Add(NominationErrors.MembershipTooShort);
        }

        if (candidate.Bans.Any(b => meet.StartDate >= b.FromDate && meet.StartDate <= b.ToDate))
        {
            refusals.Add(NominationErrors.AthleteBanned);
        }

        IReadOnlyList<string> eligibleSlugs = [];

        if (candidate.DateOfBirth is DateOnly dateOfBirth)
        {
            if (meet.StartDate.Year - dateOfBirth.Year <= YoungestRefusedAge)
            {
                refusals.Add(NominationErrors.TooYoung);
            }

            // A lifter refused as too young is still offered categories, since the board may exempt them.
            eligibleSlugs = OfferedAgeCategorySlugs(meet, dateOfBirth);

            if (eligibleSlugs.Count == 0)
            {
                refusals.Add(NominationErrors.AgeGroupNotOffered);
            }
        }
        else
        {
            refusals.Add(NominationErrors.DateOfBirthMissing);
        }

        if (candidate.HasActiveNomination || candidate.HasParticipation)
        {
            refusals.Add(NominationErrors.AlreadyRegistered);
        }

        if (!candidate.HasKennitala)
        {
            refusals.Add(NominationErrors.KennitalaMissing);
        }

        return new NominationCheck(refusals, joinedOn, meet.MemberRequiredFrom, eligibleSlugs);
    }

    // The age categories the lifter belongs to on the meet date, limited to the meet's age groups.
    internal static IReadOnlyList<string> OfferedAgeCategorySlugs(NominationMeet meet, DateOnly? dateOfBirth)
    {
        if (dateOfBirth is null)
        {
            return [];
        }

        IReadOnlyList<string> offered = meet.AgeGroups.AgeCategorySlugs();
        return [.. AgeCategory.ResolveEligibleSlugs(dateOfBirth, meet.StartDate).Where(offered.Contains)];
    }

    // The start of the latest unbroken run of Icelandic clubs on or before the day. A switch between Icelandic
    // clubs keeps the run; an entry for a country club (a foreign guest) breaks it.
    internal static DateOnly? JoinedIcelandicClubsOn(IEnumerable<NominationClubSpell> clubHistory, DateOnly day)
    {
        DateOnly? joinedOn = null;

        foreach (NominationClubSpell spell in clubHistory.Where(e => e.StartDate <= day).OrderByDescending(e => e.StartDate))
        {
            if (!spell.IsIcelandic)
            {
                break;
            }

            joinedOn = spell.StartDate;
        }

        return joinedOn;
    }
}
