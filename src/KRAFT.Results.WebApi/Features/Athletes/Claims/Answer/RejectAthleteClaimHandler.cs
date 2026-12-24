using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.Answer;

internal sealed class RejectAthleteClaimHandler(ResultsDbContext dbContext, IHttpContextService httpContextService)
{
    public async Task<Result> Handle(int claimId, CancellationToken cancellationToken)
    {
        Result<ClubAdminAccess> accessResult = await ClubAdminAccess.ForCallerAsync(dbContext, httpContextService, cancellationToken);

        if (accessResult.IsFailure)
        {
            return accessResult.Error;
        }

        ClubAdminAccess access = accessResult.FromResult();

        return await SerializableTransaction.RunAsync(
            dbContext,
            AthleteClaimErrors.NotWaiting,
            async () =>
            {
                AthleteClaim? claim = await dbContext.Set<AthleteClaim>()
                    .FirstOrDefaultAsync(c => c.AthleteClaimId == claimId, cancellationToken);

                if (claim is null)
                {
                    return AthleteClaimErrors.NotFound;
                }

                Result allowed = await access.CheckAthleteAsync(dbContext, claim.AthleteId, cancellationToken);

                if (allowed.IsFailure)
                {
                    return allowed;
                }

                Result rejected = claim.Reject(access.Caller);

                if (rejected.IsFailure)
                {
                    return rejected;
                }

                await dbContext.SaveChangesAsync(cancellationToken);

                return Result.Success();
            },
            cancellationToken);
    }
}
