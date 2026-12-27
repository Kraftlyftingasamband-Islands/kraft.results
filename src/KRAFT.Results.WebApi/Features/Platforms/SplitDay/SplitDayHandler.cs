using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.SplitDay;

// "Skipta deginum í tvo hluta": on each platform the later half of the groups goes to the second part of the day, the
// first ceil(n / 2) stay in the first. Removing the split puts every group back in the first part. A group that changes
// part gets suggested times in its new part.
internal sealed class SplitDayHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, SplitDayCommand command, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();

        return await SerializableTransaction.RunAsync(
            dbContext,
            PreparationErrors.Changed,
            async () =>
            {
                List<LiftingGroup> groups = await dbContext.Set<LiftingGroup>()
                    .Where(g => g.MeetId == meet.MeetId)
                    .OrderBy(g => g.Number)
                    .ToListAsync(cancellationToken);

                foreach (IGrouping<int, LiftingGroup> platform in groups.GroupBy(g => g.PlatformId))
                {
                    List<LiftingGroup> onPlatform = [.. platform];
                    int firstPart = (onPlatform.Count + 1) / 2;

                    for (int i = 0; i < onPlatform.Count; i++)
                    {
                        onPlatform[i].MoveTo(onPlatform[i].PlatformId, command.Split && i >= firstPart ? DayPart.Second : DayPart.First);
                    }
                }

                List<PreparationLifterRow> lifters = await PreparationLifters.ReadAsync(dbContext, meet.MeetId, cancellationToken);
                meet.Timetable(groups, lifters).SuggestMissing();

                await meet.TouchScheduleAsync(dbContext, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);
    }
}
