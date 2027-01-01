using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Bans.Correct;

internal sealed class CorrectBanHandler(
    ILogger<CorrectBanHandler> logger,
    ResultsDbContext dbContext,
    IHttpContextService httpContextService)
{
    public async Task<Result> Handle(string slug, int banId, CorrectBanCommand command, CancellationToken cancellationToken)
    {
        Result<User> caller = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (caller.IsFailure)
        {
            return Result.Failure(caller.Error);
        }

        Athlete? athlete = await dbContext.GetAthleteWithBansAsync(slug, cancellationToken);

        if (athlete is null)
        {
            return AthleteErrors.AthleteNotFound;
        }

        Result result = athlete.CorrectBan(caller.FromResult(), banId, command.From, command.To);

        if (result.IsFailure)
        {
            logger.LogWarning("Failed to correct ban {BanId} of athlete {AthleteId}: {Code}", banId, athlete.AthleteId, result.Error.Code);
            return result;
        }

        // An unchanged period would otherwise write no row, and a ban removed meanwhile would go unnoticed.
        Ban ban = athlete.Bans.First(b => b.BanId == banId);
        dbContext.Entry(ban).Property(b => b.FromDate).IsModified = true;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            logger.LogWarning(ex, "Ban {BanId} of athlete {AthleteId} was removed by another request", banId, athlete.AthleteId);
            return BanErrors.NotFound;
        }

        logger.LogInformation("Ban {BanId} of athlete {AthleteId} corrected by {Username}", banId, athlete.AthleteId, caller.FromResult().Username);

        return Result.Success();
    }
}
