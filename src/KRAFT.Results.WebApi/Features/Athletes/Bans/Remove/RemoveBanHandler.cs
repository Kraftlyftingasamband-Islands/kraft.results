using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Bans.Remove;

internal sealed class RemoveBanHandler(
    ILogger<RemoveBanHandler> logger,
    ResultsDbContext dbContext,
    IHttpContextService httpContextService)
{
    public async Task<Result> Handle(string slug, int banId, CancellationToken cancellationToken)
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

        Result result = athlete.RemoveBan(caller.FromResult(), banId);

        if (result.IsFailure)
        {
            logger.LogWarning("Failed to remove ban {BanId} of athlete {AthleteId}: {Code}", banId, athlete.AthleteId, result.Error.Code);
            return result;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            logger.LogWarning(ex, "Ban {BanId} of athlete {AthleteId} was removed by another request", banId, athlete.AthleteId);
            return BanErrors.NotFound;
        }

        logger.LogInformation("Ban {BanId} of athlete {AthleteId} removed by {Username}", banId, athlete.AthleteId, caller.FromResult().Username);

        return Result.Success();
    }
}
