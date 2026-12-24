using System.Data;

using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace KRAFT.Results.WebApi.Features.Clubs.ClubAdmins.Change;

internal sealed class ChangeClubAdminHandler
{
    private readonly ILogger<ChangeClubAdminHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly IHttpContextService _httpContextService;

    public ChangeClubAdminHandler(ILogger<ChangeClubAdminHandler> logger, ResultsDbContext dbContext, IHttpContextService httpContextService)
    {
        _logger = logger;
        _dbContext = dbContext;
        _httpContextService = httpContextService;
    }

    public async Task<Result> Handle(int userId, int? clubId, bool confirmed, CancellationToken cancellationToken)
    {
        Result<User> callerResult = await _dbContext.GetUserAsync(_httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return Result.Failure(callerResult.Error);
        }

        User caller = callerResult.FromResult();

        IExecutionStrategy strategy = _dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            // Serializable so two concurrent removals cannot both see another admin left.
            await using IDbContextTransaction transaction =
                await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

            User? user = await _dbContext.Set<User>()
                .FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);

            if (user is null)
            {
                _logger.LogWarning("User with id '{UserId}' was not found", userId);
                return Result.Failure(UserErrors.UserNotFound);
            }

            ClubAdmin? active = await _dbContext.GetActiveClubAdminAsync(userId, cancellationToken);

            if (active?.ClubId == clubId)
            {
                return Result.Success();
            }

            Club? club = null;

            if (clubId is not null)
            {
                club = await _dbContext.Set<Club>()
                    .FirstOrDefaultAsync(c => c.ClubId == clubId, cancellationToken);

                if (club is null)
                {
                    _logger.LogWarning("Club with id '{ClubId}' was not found", clubId);
                    return Result.Failure(ClubErrors.ClubNotFound);
                }

                if (club.Country != Country.Iceland)
                {
                    _logger.LogWarning("Club with id '{ClubId}' is not Icelandic", clubId);
                    return Result.Failure(ClubAdminErrors.ClubNotIcelandic);
                }

                Athlete? athlete = await _dbContext.GetLinkedAthleteWithClubHistoryAsync(userId, cancellationToken);

                if (athlete is not null && !ClubTimeline.Of(athlete.ClubHistory).StaysIn(club.ClubId, CurrentClub.Today()))
                {
                    _logger.LogWarning("User '{UserId}' cannot be admin of club '{ClubId}': their athlete is not in it from today on", userId, clubId);
                    return Result.Failure(ClubAdminErrors.AthleteNotInClub);
                }
            }

            if (active is not null)
            {
                if (!confirmed && await _dbContext.IsLastActiveAdminAsync(active, cancellationToken))
                {
                    return Result.Failure(ClubAdminErrors.LastClubAdmin);
                }

                active.End(caller);

                // Saved before the new record so the filtered unique index sees the old one ended.
                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            if (club is not null)
            {
                _dbContext.Set<ClubAdmin>().Add(ClubAdmin.Appoint(user, club, caller));
                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);

            return Result.Success();
        });
    }
}
