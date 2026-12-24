using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.GetState;

internal sealed class GetAthleteClaimStateHandler(ResultsDbContext dbContext, IHttpContextService httpContextService)
{
    public async Task<Result<AthleteClaimState>> Handle(string slug, CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        User caller = callerResult.FromResult();

        int? athleteId = await dbContext.Set<Athlete>()
            .Where(a => a.Slug == slug)
            .Select(a => (int?)a.AthleteId)
            .FirstOrDefaultAsync(cancellationToken);

        if (athleteId is null)
        {
            return AthleteErrors.AthleteNotFound;
        }

        AthleteClaim? active = await dbContext.ActiveClaimsOf(caller.UserId)
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

        if (active is not null)
        {
            return active switch
            {
                { AthleteId: int id } when id != athleteId => AthleteClaimState.NotOffered,
                { Status: AthleteClaimStatus.Approved } => AthleteClaimState.Mine,
                _ => AthleteClaimState.Waiting(active.AthleteClaimId, active.RequestedOn),
            };
        }

        if (await dbContext.IsLinkedAsync(athleteId.Value, cancellationToken))
        {
            return AthleteClaimState.NotOffered;
        }

        return AthleteClaimState.CanClaim;
    }
}
