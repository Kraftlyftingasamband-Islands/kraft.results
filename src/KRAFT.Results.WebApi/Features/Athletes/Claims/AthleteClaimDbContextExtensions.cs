using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims;

internal static class AthleteClaimDbContextExtensions
{
    internal static IQueryable<AthleteClaim> ActiveClaimsOf(this DbContext dbContext, int userId) =>
        dbContext.Set<AthleteClaim>()
            .Where(c => c.UserId == userId
                && (c.Status == AthleteClaimStatus.Waiting || c.Status == AthleteClaimStatus.Approved));

    internal static Task<bool> IsLinkedAsync(this DbContext dbContext, int athleteId, CancellationToken cancellationToken) =>
        dbContext.Set<AthleteClaim>()
            .AnyAsync(c => c.AthleteId == athleteId && c.Status == AthleteClaimStatus.Approved, cancellationToken);

    internal static Task<Athlete?> GetLinkedAthleteWithClubHistoryAsync(this DbContext dbContext, int userId, CancellationToken cancellationToken) =>
        dbContext.Set<Athlete>()
            .Include(a => a.ClubHistory)
            .Where(a => dbContext.Set<AthleteClaim>()
                .Any(c => c.AthleteId == a.AthleteId && c.UserId == userId && c.Status == AthleteClaimStatus.Approved))
            .FirstOrDefaultAsync(cancellationToken);
}
