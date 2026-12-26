using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.GetWaiting;

internal sealed class GetWaitingAthleteClaimsHandler(ResultsDbContext dbContext)
{
    public Task<IReadOnlyList<WaitingAthleteClaim>> Handle(CancellationToken cancellationToken) =>
        LoadAsync(dbContext, dbContext.Set<AthleteClaim>(), cancellationToken);

    // Oldest first. A claim waits on its club when the athlete's current club has an active admin,
    // and on KRAFT otherwise (DOMAIN.md § Club admin).
    internal static async Task<IReadOnlyList<WaitingAthleteClaim>> LoadAsync(
        ResultsDbContext dbContext,
        IQueryable<AthleteClaim> claimsInScope,
        CancellationToken cancellationToken)
    {
        List<AthleteClaim> claims = await claimsInScope
            .AsNoTracking()
            .Where(c => c.Status == AthleteClaimStatus.Waiting)
            .OrderBy(c => c.RequestedOn)
            .ThenBy(c => c.AthleteClaimId)
            .ToListAsync(cancellationToken);

        AthleteClaimRows rows = await AthleteClaimRows.LoadAsync(dbContext, claims, cancellationToken);
        Dictionary<int, int> claimantsPerAthlete = claims
            .GroupBy(c => c.AthleteId)
            .ToDictionary(g => g.Key, g => g.Count());

        List<int> clubIds = claims
            .Select(c => rows.AthleteOf(c).ClubId)
            .OfType<int>()
            .Distinct()
            .ToList();

        List<int> clubsWithAdminList = await dbContext.Set<ClubAdmin>()
            .Where(a => a.EndedOn == null && clubIds.Contains(a.ClubId))
            .Select(a => a.ClubId)
            .Distinct()
            .ToListAsync(cancellationToken);
        HashSet<int> clubsWithAdmin = [.. clubsWithAdminList];

        return claims
            .Select(c =>
            {
                AthleteClaimRows.ClaimAthlete athlete = rows.AthleteOf(c);

                return new WaitingAthleteClaim(
                    c.AthleteClaimId,
                    rows.UserNameOf(c),
                    rows.UserEmailOf(c),
                    athlete.Slug,
                    athlete.Name,
                    athlete.BirthYear,
                    athlete.Club,
                    c.RequestedOn,
                    claimantsPerAthlete[c.AthleteId],
                    athlete.ClubId is int clubId && clubsWithAdmin.Contains(clubId),
                    rows.UserIsSelfRegisteredOf(c));
            })
            .ToList();
    }
}
