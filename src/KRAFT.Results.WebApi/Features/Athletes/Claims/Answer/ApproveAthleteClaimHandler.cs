using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.Answer;

internal sealed class ApproveAthleteClaimHandler(ResultsDbContext dbContext, IHttpContextService httpContextService)
{
    public async Task<Result> Handle(int claimId, CancellationToken cancellationToken)
    {
        Result<ClubAdminAccess> accessResult = await ClubAdminAccess.ForCallerAsync(dbContext, httpContextService, cancellationToken);

        if (accessResult.IsFailure)
        {
            return accessResult.Error;
        }

        ClubAdminAccess access = accessResult.FromResult();
        User caller = access.Caller;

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

                // The claim keeps who approved it; a club admin vouching for themselves is no check at all.
                if (!access.IsGlobalAdmin && claim.UserId == caller.UserId)
                {
                    return AthleteClaimErrors.OwnClaim;
                }

                Result approved = claim.Approve(caller);

                if (approved.IsFailure)
                {
                    return approved;
                }

                Result stays = await CheckClubAdminStaysAsync(claim, cancellationToken);

                if (stays.IsFailure)
                {
                    return stays;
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

    // A club admin's athlete stays in the club they administer (DOMAIN.md § Club admin).
    private async Task<Result> CheckClubAdminStaysAsync(AthleteClaim claim, CancellationToken cancellationToken)
    {
        if (claim.UserId is not int userId)
        {
            return Result.Success();
        }

        ClubAdmin? appointment = await dbContext.GetActiveClubAdminAsync(userId, cancellationToken);

        if (appointment is null)
        {
            return Result.Success();
        }

        List<ClubHistoryEntry> history = await dbContext.Set<ClubHistoryEntry>()
            .Where(e => e.AthleteId == claim.AthleteId)
            .ToListAsync(cancellationToken);

        return ClubTimeline.Of(history).StaysIn(appointment.ClubId, CurrentClub.Today())
            ? Result.Success()
            : Result.Failure(AthleteClaimErrors.ClubAdminOfOtherClub);
    }
}
