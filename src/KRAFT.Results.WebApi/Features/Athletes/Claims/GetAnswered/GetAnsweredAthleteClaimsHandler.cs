using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Claims;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.GetAnswered;

internal sealed class GetAnsweredAthleteClaimsHandler(ResultsDbContext dbContext)
{
    internal const int PageSize = 20;

    public async Task<PagedResponse<AnsweredAthleteClaim>> Handle(int page, CancellationToken cancellationToken)
    {
        int safePage = Math.Max(page, 1);

        // Withdrawn claims were never answered.
        IQueryable<AthleteClaim> answered = dbContext.Set<AthleteClaim>()
            .AsNoTracking()
            .Where(c => c.Status == AthleteClaimStatus.Approved
                || c.Status == AthleteClaimStatus.Rejected
                || c.Status == AthleteClaimStatus.Undone);

        int totalCount = await answered.CountAsync(cancellationToken);

        List<AthleteClaim> claims = await answered
            .OrderByDescending(c => c.AnsweredOn)
            .ThenByDescending(c => c.AthleteClaimId)
            .Skip((safePage - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(cancellationToken);

        AthleteClaimRows rows = await AthleteClaimRows.LoadAsync(dbContext, claims, cancellationToken);

        List<AnsweredAthleteClaim> items = claims
            .Select(c =>
            {
                AthleteClaimRows.ClaimAthlete athlete = rows.AthleteOf(c);

                return new AnsweredAthleteClaim(
                    c.AthleteClaimId,
                    rows.UserNameOf(c),
                    rows.UserEmailOf(c),
                    athlete.Slug,
                    athlete.Name,
                    Outcome(c.Status),
                    c.AnsweredOn!.Value,
                    c.AnsweredBy!);
            })
            .ToList();

        return new PagedResponse<AnsweredAthleteClaim>(items, safePage, PageSize, totalCount);
    }

    private static AnsweredAthleteClaimOutcome Outcome(AthleteClaimStatus status) =>
        status switch
        {
            AthleteClaimStatus.Approved => AnsweredAthleteClaimOutcome.Approved,
            AthleteClaimStatus.Rejected => AnsweredAthleteClaimOutcome.Rejected,
            AthleteClaimStatus.Undone => AnsweredAthleteClaimOutcome.Undone,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Only answered claims have an outcome."),
        };
}
