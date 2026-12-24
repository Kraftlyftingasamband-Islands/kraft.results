using KRAFT.Results.Contracts.Claims;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.GetWaiting;

internal sealed class GetWaitingAthleteClaimsHandler(ResultsDbContext dbContext)
{
    public async Task<IReadOnlyList<WaitingAthleteClaim>> Handle(CancellationToken cancellationToken)
    {
        List<AthleteClaim> claims = await dbContext.Set<AthleteClaim>()
            .AsNoTracking()
            .Where(c => c.Status == AthleteClaimStatus.Waiting)
            .OrderBy(c => c.RequestedOn)
            .ThenBy(c => c.AthleteClaimId)
            .ToListAsync(cancellationToken);

        AthleteClaimRows rows = await AthleteClaimRows.LoadAsync(dbContext, claims, cancellationToken);
        Dictionary<int, int> claimantsPerAthlete = claims
            .GroupBy(c => c.AthleteId)
            .ToDictionary(g => g.Key, g => g.Count());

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
                    claimantsPerAthlete[c.AthleteId]);
            })
            .ToList();
    }
}
