using System.Data;

using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace KRAFT.Results.WebApi.Features.Users.Delete;

internal sealed class DeleteUserHandler
{
    private readonly ILogger<DeleteUserHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly IHttpContextService _httpContextService;

    public DeleteUserHandler(ILogger<DeleteUserHandler> logger, ResultsDbContext dbContext, IHttpContextService httpContextService)
    {
        _logger = logger;
        _dbContext = dbContext;
        _httpContextService = httpContextService;
    }

    public async Task<Result> Handle(int userId, bool confirmed, CancellationToken cancellationToken)
    {
        Result<User> callerResult = await _dbContext.GetUserAsync(_httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return Result.Failure(callerResult.Error);
        }

        User caller = callerResult.FromResult();

        if (caller.UserId == userId)
        {
            _logger.LogWarning("User {Username} attempted to delete their own account", caller.Username);
            return Result.Failure(UserErrors.CannotDeleteSelf);
        }

        IExecutionStrategy strategy = _dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            // Serializable so two concurrent deletions cannot both see another club admin left.
            await using IDbContextTransaction transaction =
                await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

            User? user = await _dbContext.Set<User>()
                .Where(x => x.UserId == userId)
                .FirstOrDefaultAsync(cancellationToken);

            if (user is null)
            {
                _logger.LogWarning("User with id '{UserId}' was not found", userId);
                return Result.Failure(UserErrors.UserNotFound);
            }

            ClubAdmin? active = await _dbContext.GetActiveClubAdminAsync(userId, cancellationToken);

            if (active is not null)
            {
                if (!confirmed && await _dbContext.IsLastActiveAdminAsync(active, cancellationToken))
                {
                    return Result.Failure(ClubAdminErrors.LastClubAdmin);
                }

                active.End(caller);
                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            // The claim outlives the account as history, and the athlete is free to be claimed again.
            AthleteClaim? claim = await _dbContext.ActiveClaimsOf(userId).FirstOrDefaultAsync(cancellationToken);

            if (claim?.Status == AthleteClaimStatus.Waiting)
            {
                claim.Withdraw(caller);
            }
            else
            {
                claim?.Undo(caller);
            }

            _dbContext.Set<User>().Remove(user);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Result.Success();
        });
    }
}
