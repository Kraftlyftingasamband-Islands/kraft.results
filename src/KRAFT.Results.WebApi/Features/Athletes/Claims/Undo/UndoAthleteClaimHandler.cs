using System.Linq.Expressions;

using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.Undo;

internal sealed class UndoAthleteClaimHandler(ResultsDbContext dbContext, IHttpContextService httpContextService)
{
    // A global admin undoes any approved link by its claim id, a club admin one on an athlete of their club.
    public async Task<Result> HandleById(int claimId, CancellationToken cancellationToken)
    {
        Result<ClubAdminAccess> accessResult = await ClubAdminAccess.ForCallerAsync(dbContext, httpContextService, cancellationToken);

        if (accessResult.IsFailure)
        {
            return accessResult.Error;
        }

        ClubAdminAccess access = accessResult.FromResult();

        return await Undo(
            access.Caller,
            c => c.AthleteClaimId == claimId,
            claim => access.CheckAthleteAsync(dbContext, claim.AthleteId, cancellationToken),
            cancellationToken);
    }

    // "Þetta er ekki ég": the caller ends the link to their own athlete.
    public async Task<Result> HandleMine(CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        User caller = callerResult.FromResult();

        return await Undo(
            caller,
            c => c.UserId == caller.UserId && c.Status == AthleteClaimStatus.Approved,
            _ => Task.FromResult(Result.Success()),
            cancellationToken);
    }

    private Task<Result> Undo(
        User caller,
        Expression<Func<AthleteClaim, bool>> select,
        Func<AthleteClaim, Task<Result>> authorize,
        CancellationToken cancellationToken) =>
        SerializableTransaction.RunAsync(
            dbContext,
            AthleteClaimErrors.NotApproved,
            async () =>
            {
                AthleteClaim? claim = await dbContext.Set<AthleteClaim>()
                    .FirstOrDefaultAsync(select, cancellationToken);

                if (claim is null)
                {
                    return AthleteClaimErrors.NotFound;
                }

                Result allowed = await authorize(claim);

                if (allowed.IsFailure)
                {
                    return allowed;
                }

                Result undone = claim.Undo(caller);

                if (undone.IsFailure)
                {
                    return undone;
                }

                await dbContext.SaveChangesAsync(cancellationToken);

                return Result.Success();
            },
            cancellationToken);
}
