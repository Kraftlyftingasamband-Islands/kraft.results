using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Athletes.Claims.GetWaiting;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Users.GetMe;

internal sealed class GetMeHandler(ResultsDbContext dbContext, IHttpContextService httpContextService)
{
    public async Task<Result<CurrentUser>> Handle(CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        int userId = callerResult.FromResult().UserId;

        CurrentUserAthlete? athlete = await dbContext.Set<AthleteClaim>()
            .Where(c => c.UserId == userId && c.Status == AthleteClaimStatus.Approved)
            .Join(
                dbContext.Set<Athlete>(),
                c => c.AthleteId,
                a => a.AthleteId,
                (c, a) => new CurrentUserAthlete(a.Slug, a.Firstname + " " + a.Lastname))
            .FirstOrDefaultAsync(cancellationToken);

        CurrentUserClub? administeredClub = await dbContext.Set<ClubAdmin>()
            .Where(a => a.UserId == userId && a.EndedOn == null)
            .Join(
                dbContext.Set<Club>(),
                a => a.ClubId,
                c => c.ClubId,
                (a, c) => new CurrentUserClub(c.Slug, c.Title))
            .FirstOrDefaultAsync(cancellationToken);

        // A user has at most one waiting claim; answered, withdrawn and undone claims give none.
        IReadOnlyList<WaitingAthleteClaim> waiting = await GetWaitingAthleteClaimsHandler.LoadAsync(
            dbContext,
            dbContext.Set<AthleteClaim>().Where(c => c.UserId == userId),
            cancellationToken);
        CurrentUserClaim? waitingClaim = waiting
            .Select(c => new CurrentUserClaim(c.AthleteSlug, c.AthleteName, c.WaitsOnClub))
            .FirstOrDefault();

        return new CurrentUser(athlete, administeredClub, waitingClaim);
    }
}
