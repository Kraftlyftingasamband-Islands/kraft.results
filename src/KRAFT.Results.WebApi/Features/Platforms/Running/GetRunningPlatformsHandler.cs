using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Platforms.Live;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.Running;

// A platform is running while its meet is ongoing today, it had an action within IdleLimit, and lifts are left on it.
internal sealed class GetRunningPlatformsHandler(ResultsDbContext dbContext, LivePlatforms livePlatforms, TimeProvider timeProvider)
{
    // A platform left unfinished stops counting as running after this long without an action.
    internal static readonly TimeSpan IdleLimit = TimeSpan.FromHours(2);

    internal async Task<RunningPlatforms> Handle(CancellationToken cancellationToken)
    {
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        DateOnly today = DateOnly.FromDateTime(now);
        DateTime activeSince = now - IdleLimit;

        var recent = await dbContext.Set<Platform>()
            .AsNoTracking()
            .Where(p => p.LastActionAt != null && p.LastActionAt > activeSince)
            .Join(dbContext.Set<Meet>().AsNoTracking(), p => p.MeetId, m => m.MeetId, (p, m) => new { p.PlatformId, Meet = m })
            .ToListAsync(cancellationToken);

        foreach (var candidate in recent.Where(c => c.Meet.Days.IsOngoingOn(today)))
        {
            LivePlatform live = await livePlatforms.LoadAsync(new LivePlatformKey(candidate.Meet, candidate.PlatformId), track: false, cancellationToken);

            if (live.Order.Position is not null)
            {
                return new RunningPlatforms(Running: true);
            }
        }

        return new RunningPlatforms(Running: false);
    }
}
