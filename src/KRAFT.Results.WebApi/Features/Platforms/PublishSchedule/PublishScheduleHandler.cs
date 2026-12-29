using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.PublishSchedule;

// The schedule is public once published (DOMAIN.md § Schedule). Empty groups are hidden, so a session of
// empty groups needs no time.
internal sealed class PublishScheduleHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result> Publish(string slug, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        if (meet.IsRegistrationOpenOn(DateOnly.FromDateTime(now)))
        {
            return PreparationErrors.ScheduleRegistrationOpen;
        }

        return await SerializableTransaction.RunAsync(
            dbContext,
            PreparationErrors.Changed,
            async () =>
            {
                List<LiftingGroup> groups = await dbContext.Set<LiftingGroup>()
                    .AsNoTracking()
                    .Where(g => g.MeetId == meet.MeetId)
                    .ToListAsync(cancellationToken);

                Dictionary<int, int> liftersByGroup = await PreparationLifters.CountByGroupAsync(dbContext, meet.MeetId, cancellationToken);
                MeetTimetable timetable = await MeetTimetable.LoadAsync(dbContext, meet.MeetId, meet.Lifts, cancellationToken);

                if (groups.Any(g => liftersByGroup.ContainsKey(g.LiftingGroupId) && timetable.For(g.LiftingSessionId) is null))
                {
                    return PreparationErrors.SessionWithoutWeighIn;
                }

                Meet tracked = await dbContext.Set<Meet>().FirstAsync(m => m.MeetId == meet.MeetId, cancellationToken);
                tracked.PublishSchedule(now);
                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);
    }

    public async Task<Result> Unpublish(string slug, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        Meet tracked = await dbContext.Set<Meet>().FirstAsync(m => m.MeetId == meetResult.FromResult().MeetId, cancellationToken);
        tracked.UnpublishSchedule();
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
