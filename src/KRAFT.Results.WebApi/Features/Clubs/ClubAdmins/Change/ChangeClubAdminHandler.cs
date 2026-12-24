using System.Data;

using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace KRAFT.Results.WebApi.Features.Clubs.ClubAdmins.Change;

internal sealed class ChangeClubAdminHandler
{
    private const int Deadlock = 1205;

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
        Result<ClubAdminAccess> accessResult = await ClubAdminAccess.ForCallerAsync(_dbContext, _httpContextService, cancellationToken);

        if (accessResult.IsFailure)
        {
            return Result.Failure(accessResult.Error);
        }

        ClubAdminAccess access = accessResult.FromResult();
        User caller = access.Caller;

        // Only a global admin may knowingly leave a club without an admin (DOMAIN.md § Club admin).
        bool mayLeaveClubWithoutAdmin = access.IsGlobalAdmin && confirmed;

        IExecutionStrategy strategy = _dbContext.Database.CreateExecutionStrategy();

        try
        {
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

                Result allowed = await AuthorizeAsync(access, userId, active, clubId, cancellationToken);

                if (allowed.IsFailure)
                {
                    return allowed;
                }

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
                    if (!mayLeaveClubWithoutAdmin && await _dbContext.IsLastActiveAdminAsync(active, cancellationToken))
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
        catch (Exception ex) when (IsDeadlock(ex))
        {
            // Two admins removing each other at once: the loser is the deadlock victim, and by the time it
            // could retry the other has left only one admin.
            return Result.Failure(ClubAdminErrors.LastClubAdmin);
        }
    }

    // https://learn.microsoft.com/sql/relational-databases/errors-events/database-engine-events-and-errors-1000-to-1999
    // EF Core wraps the SqlException, once or twice depending on where the deadlock hits.
    private static bool IsDeadlock(Exception ex)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current is SqlException { Number: Deadlock })
            {
                return true;
            }
        }

        return false;
    }

    // A club admin may appoint a user linked to an athlete of their club who administers no club, and
    // remove any admin of their club, themselves included.
    private async Task<Result> AuthorizeAsync(ClubAdminAccess access, int userId, ClubAdmin? active, int? clubId, CancellationToken cancellationToken)
    {
        if (access.IsGlobalAdmin)
        {
            return Result.Success();
        }

        if (clubId is null)
        {
            return access.Covers(active?.ClubId) ? Result.Success() : Result.Failure(ClubAdminErrors.Forbidden);
        }

        if (!access.Covers(clubId))
        {
            return Result.Failure(ClubAdminErrors.Forbidden);
        }

        if (active?.ClubId == clubId)
        {
            return Result.Success();
        }

        if (active is not null)
        {
            return Result.Failure(ClubAdminErrors.Forbidden);
        }

        bool linkedToAthleteInClub = await _dbContext.Set<Athlete>()
            .Where(a => _dbContext.Set<AthleteClaim>()
                .Any(c => c.AthleteId == a.AthleteId && c.UserId == userId && c.Status == AthleteClaimStatus.Approved))
            .WithCurrentClub(CurrentClub.Today())
            .AnyAsync(a => a.Club != null && a.Club.ClubId == clubId, cancellationToken);

        return linkedToAthleteInClub ? Result.Success() : Result.Failure(ClubAdminErrors.Forbidden);
    }
}
