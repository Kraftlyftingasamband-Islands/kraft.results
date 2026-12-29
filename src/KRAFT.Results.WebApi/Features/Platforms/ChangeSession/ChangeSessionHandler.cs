using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Services;

namespace KRAFT.Results.WebApi.Features.Platforms.ChangeSession;

// Saves a session's day and typed weigh-in start (DOMAIN.md § Schedule); every other time follows from them.
internal sealed class ChangeSessionHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, int sessionId, ChangeSessionCommand command, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();

        if (!meet.Meet.Days.Contains(command.Day))
        {
            return PreparationErrors.DayOutsideMeet;
        }

        return await SerializableTransaction.RunAsync(
            dbContext,
            PreparationErrors.Changed,
            async () =>
            {
                MeetSessions sessions = await MeetSessions.LoadAsync(dbContext, meet.MeetId, cancellationToken);
                Dictionary<int, int> liftersByGroup = await PreparationLifters.CountByGroupAsync(dbContext, meet.MeetId, cancellationToken);
                Result changed = sessions.ChangeSession(sessionId, command.Day, command.WeighInFrom, liftersByGroup, meet.Lifts);

                if (changed.IsFailure)
                {
                    return changed;
                }

                await meet.TouchScheduleAsync(dbContext, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);
    }
}
