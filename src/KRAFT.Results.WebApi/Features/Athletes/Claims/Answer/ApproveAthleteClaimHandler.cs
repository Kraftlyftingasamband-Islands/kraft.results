using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.Answer;

internal sealed class ApproveAthleteClaimHandler(ResultsDbContext dbContext, IHttpContextService httpContextService)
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

                Result approved = claim.Approve(caller);

                if (approved.IsFailure)
                {
                    return approved;
                }

                // An athlete is one person, so approving one claim answers every other claim on it.
                List<AthleteClaim> rivals = await dbContext.Set<AthleteClaim>()
                    .Where(c => c.AthleteId == claim.AthleteId
                        && c.Status == AthleteClaimStatus.Waiting
                        && c.AthleteClaimId != claim.AthleteClaimId)
                    .ToListAsync(cancellationToken);

                foreach (AthleteClaim rival in rivals)
                {
                    rival.Reject(caller);
                }

                await dbContext.SaveChangesAsync(cancellationToken);

                return Result.Success();
            },
            cancellationToken);
    }
}
