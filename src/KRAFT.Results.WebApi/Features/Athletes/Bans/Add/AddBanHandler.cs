using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

namespace KRAFT.Results.WebApi.Features.Athletes.Bans.Add;

internal sealed class AddBanHandler(
    ILogger<AddBanHandler> logger,
    ResultsDbContext dbContext,
    IHttpContextService httpContextService)
{
    public async Task<Result<int>> Handle(string slug, AddBanCommand command, CancellationToken cancellationToken)
    {
        Result<User> caller = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (caller.IsFailure)
        {
            return caller.Error;
        }

        Athlete? athlete = await dbContext.GetAthleteWithBansAsync(slug, cancellationToken);

        if (athlete is null)
        {
            return AthleteErrors.AthleteNotFound;
        }

        Result<Ban> result = athlete.AddBan(caller.FromResult(), command.From, command.To);

        if (result.IsFailure)
        {
            logger.LogWarning("Failed to add a ban for athlete {AthleteId}: {Code}", athlete.AthleteId, result.Error.Code);
            return result.Error;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        Ban ban = result.FromResult();
        logger.LogInformation("Ban {BanId} of athlete {AthleteId} added by {Username}", ban.BanId, athlete.AthleteId, caller.FromResult().Username);

        return ban.BanId;
    }
}
