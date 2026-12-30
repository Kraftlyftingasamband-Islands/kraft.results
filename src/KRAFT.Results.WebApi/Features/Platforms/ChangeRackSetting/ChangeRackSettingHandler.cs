using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.ChangeRackSetting;

// Changes one rack setting of a lifter, weighed in or not (DOMAIN.md § Weigh-in). It is no platform action, so
// "Afturkalla" never takes it back.
internal sealed class ChangeRackSettingHandler(
    ILogger<ChangeRackSettingHandler> logger,
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, string athleteSlug, ChangeRackSettingCommand command, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        if (command.Setting is not RackSetting setting)
        {
            return WeighInErrors.RackSettingUnknown;
        }

        PreparationMeet meet = meetResult.FromResult();
        Result<RackSettingsChange> changeResult = RackSettingsChange.Create([setting], command.Settings ?? RackSettings.None, meet.Meet.Category.GetDisciplines());

        if (changeResult.IsFailure)
        {
            return changeResult.Error;
        }

        Result<User> userResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (userResult.IsFailure)
        {
            return userResult.Error;
        }

        int? athleteId = await dbContext.Set<Athlete>()
            .Where(a => a.Slug == athleteSlug)
            .Select(a => (int?)a.AthleteId)
            .FirstOrDefaultAsync(cancellationToken);

        if (athleteId is not int lifter)
        {
            return PreparationErrors.LifterNotFound;
        }

        string username = userResult.FromResult().Username;

        Result saved = await SerializableTransaction.RunAsync(
            dbContext,
            PreparationErrors.Changed,
            async () =>
            {
                PreparationEntities entities = await PreparationEntities.LockAsync(dbContext, meet.MeetId, lifter, cancellationToken);

                if (!entities.Holds(lifter))
                {
                    return PreparationErrors.LifterNotFound;
                }

                entities.ChangeRackSettings(lifter, changeResult.FromResult(), username);
                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);

        if (saved.IsSuccess)
        {
            logger.LogInformation("Changed rack setting {Setting} of athlete {AthleteId} at meet {MeetId}", setting, lifter, meet.MeetId);
        }

        return saved;
    }
}
