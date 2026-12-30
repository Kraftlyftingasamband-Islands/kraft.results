using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms.Live;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.Displays;

// Finds the platform a display key opens (DOMAIN.md § Displays). The key works until the meet's last day has passed.
internal sealed class PlatformDisplays(ResultsDbContext dbContext, LivePlatforms platforms, RecordAttemptCheck recordAttempts, ProjectedPlace projectedPlace, TimeProvider timeProvider)
{
    internal async Task<Result<LivePlatformKey>> FindAsync(string key, CancellationToken cancellationToken)
    {
        if (PlatformDisplayKey.TryParse(key) is not PlatformDisplayKey parsed)
        {
            return DisplayErrors.NotFound;
        }

        PlatformMeet? platform = await dbContext.Set<Platform>()
            .AsNoTracking()
            .Where(p => p.DisplayKey == parsed)
            .Select(p => new PlatformMeet(p.PlatformId, p.MeetId))
            .FirstOrDefaultAsync(cancellationToken);

        if (platform is null)
        {
            return DisplayErrors.NotFound;
        }

        Meet meet = await dbContext.Set<Meet>()
            .AsNoTracking()
            .FirstAsync(m => m.MeetId == platform.MeetId, cancellationToken);

        if (DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime) > meet.Days.LastDay)
        {
            return DisplayErrors.NotFound;
        }

        return new LivePlatformKey(meet, platform.PlatformId);
    }

    internal async Task<DisplayState> ReadAsync(LivePlatformKey key, CancellationToken cancellationToken)
    {
        LivePlatform live = await platforms.LoadAsync(key, track: false, cancellationToken);
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        decimal? currentRecord = null;
        int? placeIfGood = null;

        if (live.Order.CurrentSlot is LiftSlot slot && live.Order.Current is RoundEntry current && live.Find(slot.ParticipationId) is Participation lifter)
        {
            currentRecord = await recordAttempts.RecordToBeatAsync(slot.ParticipationId, slot.Discipline, current.Weight, cancellationToken);
            placeIfGood = await projectedPlace.IfGoodAsync(key.Meet, lifter, slot.Discipline, slot.Round, current.Weight, now, cancellationToken);
        }

        DisplayStarts starts = await platforms.DisplayStartsAsync(live, cancellationToken);
        return live.ToDisplay(now, starts, currentRecord, placeIfGood);
    }

    private sealed record class PlatformMeet(int PlatformId, int MeetId);
}
