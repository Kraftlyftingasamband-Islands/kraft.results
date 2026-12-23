using KRAFT.Results.WebApi.Features.Clubs;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

internal static class ClubHistoryDbContextExtensions
{
    internal static Task<Athlete?> GetAthleteWithClubHistoryAsync(this ResultsDbContext dbContext, string slug, CancellationToken cancellationToken) =>
        dbContext.Set<Athlete>()
            .Include(a => a.ClubHistory)
            .Where(a => a.Slug == slug)
            .FirstOrDefaultAsync(cancellationToken);

    internal static Task<Club?> GetClubAsync(this ResultsDbContext dbContext, int clubId, CancellationToken cancellationToken) =>
        dbContext.Set<Club>()
            .Where(c => c.ClubId == clubId)
            .FirstOrDefaultAsync(cancellationToken);
}
