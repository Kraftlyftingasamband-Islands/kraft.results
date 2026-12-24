using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.Withdraw;

internal sealed class WithdrawAthleteClaimHandler(ResultsDbContext dbContext, IHttpContextService httpContextService)
{
    public async Task<Result> Handle(int claimId, CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        User caller = callerResult.FromResult();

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

                if (claim.UserId != caller.UserId)
                {
                    return AthleteClaimErrors.NotOwner;
                }

                Result withdrawn = claim.Withdraw(caller);

                if (withdrawn.IsFailure)
                {
                    return withdrawn;
                }

                await dbContext.SaveChangesAsync(cancellationToken);

                return Result.Success();
            },
            cancellationToken);
    }
}
