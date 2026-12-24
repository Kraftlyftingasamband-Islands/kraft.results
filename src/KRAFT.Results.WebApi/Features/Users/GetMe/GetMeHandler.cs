using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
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

        return new CurrentUser(athlete);
    }
}
