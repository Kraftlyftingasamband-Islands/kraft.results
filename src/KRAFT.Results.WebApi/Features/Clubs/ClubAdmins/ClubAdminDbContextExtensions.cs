using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;

internal static class ClubAdminDbContextExtensions
{
    internal static Task<ClubAdmin?> GetActiveClubAdminAsync(this DbContext dbContext, int userId, CancellationToken cancellationToken) =>
        dbContext.Set<ClubAdmin>()
            .Where(a => a.UserId == userId && a.EndedOn == null)
            .FirstOrDefaultAsync(cancellationToken);

    internal static async Task<bool> IsLastActiveAdminAsync(this DbContext dbContext, ClubAdmin active, CancellationToken cancellationToken) =>
        !await dbContext.Set<ClubAdmin>()
            .AnyAsync(
                a => a.ClubId == active.ClubId && a.EndedOn == null && a.ClubAdminId != active.ClubAdminId,
                cancellationToken);
}
