using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.Request;

internal sealed class RequestAthleteClaimHandler(ResultsDbContext dbContext, IHttpContextService httpContextService)
{
    public async Task<Result<AthleteClaimState>> Handle(string slug, CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        User caller = callerResult.FromResult();
        AthleteClaim? claim = null;

        Result result = await SerializableTransaction.RunAsync(
            dbContext,
            AthleteClaimErrors.UserHasClaim,
            async () =>
            {
                Athlete? athlete = await dbContext.Set<Athlete>()
                    .FirstOrDefaultAsync(a => a.Slug == slug, cancellationToken);

                if (athlete is null)
                {
                    return AthleteErrors.AthleteNotFound;
                }

                if (await dbContext.ActiveClaimsOf(caller.UserId).AnyAsync(cancellationToken))
                {
                    return AthleteClaimErrors.UserHasClaim;
                }

                if (await dbContext.IsLinkedAsync(athlete.AthleteId, cancellationToken))
                {
                    return AthleteClaimErrors.AthleteLinked;
                }

                claim = AthleteClaim.Request(caller, athlete);
                dbContext.Set<AthleteClaim>().Add(claim);
                await dbContext.SaveChangesAsync(cancellationToken);

                return Result.Success();
            },
            cancellationToken);

        if (result.IsFailure)
        {
            return result.Error;
        }

        return AthleteClaimState.Waiting(claim!.AthleteClaimId, claim.RequestedOn);
    }
}
