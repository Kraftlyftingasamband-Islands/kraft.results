using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;

// Club admin rights are read from the ClubAdmin record on every request, never from the token, so a
// removed admin loses them at once (docs/adr/0007-club-admin-rights-from-database.md). A global admin
// acts for every club; anyone else only for the club of their active appointment.
internal sealed record class ClubAdminAccess(User Caller, bool IsGlobalAdmin, int? ClubId)
{
    // Refuses a caller who is neither a global admin nor an active club admin, before any resource is read.
    internal static async Task<Result<ClubAdminAccess>> ForCallerAsync(
        ResultsDbContext dbContext,
        IHttpContextService httpContextService,
        CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        User caller = callerResult.FromResult();
        ClubAdmin? appointment = await dbContext.GetActiveClubAdminAsync(caller.UserId, cancellationToken);

        if (httpContextService.IsInRole("Admin"))
        {
            return new ClubAdminAccess(caller, IsGlobalAdmin: true, appointment?.ClubId);
        }

        if (appointment is null)
        {
            return ClubAdminErrors.Forbidden;
        }

        return new ClubAdminAccess(caller, IsGlobalAdmin: false, appointment.ClubId);
    }

    internal static async Task<Result<ClubAdminAccess>> ForClubAsync(
        ResultsDbContext dbContext,
        IHttpContextService httpContextService,
        int clubId,
        CancellationToken cancellationToken)
    {
        Result<ClubAdminAccess> access = await ForCallerAsync(dbContext, httpContextService, cancellationToken);

        if (access.IsFailure)
        {
            return access;
        }

        return access.FromResult().Covers(clubId) ? access : ClubAdminErrors.Forbidden;
    }

    internal bool Covers(int? clubId) => IsGlobalAdmin || (clubId is not null && clubId == ClubId);

    // The athlete's club is their current club today (DOMAIN.md § Club history).
    internal async Task<Result> CheckAthleteAsync(ResultsDbContext dbContext, int athleteId, CancellationToken cancellationToken)
    {
        if (IsGlobalAdmin)
        {
            return Result.Success();
        }

        bool inClub = await dbContext.Set<Athlete>()
            .Where(a => a.AthleteId == athleteId)
            .WithCurrentClub(CurrentClub.Today())
            .AnyAsync(a => a.Club != null && a.Club.ClubId == ClubId, cancellationToken);

        return inClub ? Result.Success() : Result.Failure(ClubAdminErrors.Forbidden);
    }
}
