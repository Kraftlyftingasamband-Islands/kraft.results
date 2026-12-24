using System.Linq.Expressions;

using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.Undo;

internal sealed class UndoAthleteClaimHandler(ResultsDbContext dbContext, IHttpContextService httpContextService)
{
    // A global admin undoes any approved link by its claim id.
    public Task<Result> HandleById(int claimId, CancellationToken cancellationToken) =>
        Handle(caller => c => c.AthleteClaimId == claimId, cancellationToken);

    // "Þetta er ekki ég": the caller ends the link to their own athlete.
    public Task<Result> HandleMine(CancellationToken cancellationToken) =>
        Handle(
            caller => c => c.UserId == caller.UserId && c.Status == AthleteClaimStatus.Approved,
            cancellationToken);

    private async Task<Result> Handle(
        Func<User, Expression<Func<AthleteClaim, bool>>> select,
        CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        User caller = callerResult.FromResult();

        return await SerializableTransaction.RunAsync(
            dbContext,
            AthleteClaimErrors.NotApproved,
            async () =>
            {
                AthleteClaim? claim = await dbContext.Set<AthleteClaim>()
                    .FirstOrDefaultAsync(select(caller), cancellationToken);

                if (claim is null)
                {
                    return AthleteClaimErrors.NotFound;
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
}
