using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes;

// A global admin, the athlete's linked user and the admins of the athlete's current club may read and
// set the kennitala (DOMAIN.md § Kennitala).
internal sealed record class KennitalaAccess(User Caller, bool IsGlobalAdmin)
{
    internal static async Task<Result<KennitalaAccess>> ForAsync(
        ResultsDbContext dbContext,
        IHttpContextService httpContextService,
        int athleteId,
        CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        User caller = callerResult.FromResult();

        if (httpContextService.IsInRole("Admin"))
        {
            return new KennitalaAccess(caller, IsGlobalAdmin: true);
        }

        bool isLinkedUser = await dbContext.ActiveClaimsOf(caller.UserId)
            .AnyAsync(c => c.AthleteId == athleteId && c.Status == AthleteClaimStatus.Approved, cancellationToken);

        if (isLinkedUser || await IsAdminOfCurrentClubAsync(dbContext, caller, athleteId, cancellationToken))
        {
            return new KennitalaAccess(caller, IsGlobalAdmin: false);
        }

        return KennitalaErrors.Forbidden;
    }

    private static async Task<bool> IsAdminOfCurrentClubAsync(
        ResultsDbContext dbContext,
        User caller,
        int athleteId,
        CancellationToken cancellationToken)
    {
        ClubAdmin? clubAdmin = await dbContext.GetActiveClubAdminAsync(caller.UserId, cancellationToken);

        if (clubAdmin is null)
        {
            return false;
        }

        return await dbContext.Set<Athlete>()
            .Where(a => a.AthleteId == athleteId)
            .WithCurrentClub(CurrentClub.Today())
            .AnyAsync(a => a.Club != null && a.Club.ClubId == clubAdmin.ClubId, cancellationToken);
    }
}
