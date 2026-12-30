using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// Finds a platform the caller may run and loads everything its order needs (DOMAIN.md § Running a platform).
internal sealed class LivePlatforms(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    // Checks the caller and the day: those MeetOperatorAccess admits, on days the meet is ongoing.
    internal async Task<Result<LivePlatformKey>> FindAsync(string slug, int number, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        Meet meet = meetResult.FromResult().Meet;

        if (!meet.Days.IsOngoingOn(DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime)))
        {
            return LivePlatformErrors.MeetNotOngoing;
        }

        int? platformId = await dbContext.Set<Platform>()
            .Where(p => p.MeetId == meet.MeetId && p.Number == number)
            .Select(p => (int?)p.PlatformId)
            .FirstOrDefaultAsync(cancellationToken);

        if (platformId is not int id)
        {
            return PreparationErrors.PlatformNotFound;
        }

        return new LivePlatformKey(meet, id);
    }

    // When the lifter's session starts, typed or suggested; a suggested start needs the groups of every platform.
    internal async Task<DateTime?> SessionStartAsync(LivePlatformKey key, Participation participation, CancellationToken cancellationToken)
    {
        int sessionId = await dbContext.Set<LiftingGroup>()
            .Where(g => g.LiftingGroupId == participation.LiftingGroupId)
            .Select(g => g.LiftingSessionId)
            .FirstAsync(cancellationToken);
        return await StartOfAsync(key, sessionId, cancellationToken);
    }

    // The start a platform's state may wait for; the timetable is loaded only before a session's first lift.
    internal async Task<DateTime?> AwaitedStartAsync(LivePlatform live, CancellationToken cancellationToken) =>
        live.SessionBeforeItsFirstLift is int sessionId
            ? await StartOfAsync(live.Key, sessionId, cancellationToken)
            : null;

    // Tracked for a command, so the participation and platform it changes are saved with it.
    internal async Task<LivePlatform> LoadAsync(LivePlatformKey key, bool track, CancellationToken cancellationToken)
    {
        IQueryable<Platform> platforms = dbContext.Set<Platform>();
        IQueryable<LiftingGroup> groups = dbContext.Set<LiftingGroup>().AsNoTracking();
        IQueryable<Participation> participations = dbContext.Set<Participation>()
            .Include(p => p.Athlete)
            .Include(p => p.Club)
            .Include(p => p.WeightCategory)
            .Include(p => p.AgeCategory)
            .Include(p => p.Attempts)
            .Include(p => p.RequestedWeights)
            .AsSplitQuery();

        if (!track)
        {
            platforms = platforms.AsNoTracking();
            participations = participations.AsNoTracking();
        }

        Platform platform = await platforms.FirstAsync(p => p.PlatformId == key.PlatformId, cancellationToken);
        List<LiftingGroup> platformGroups = await groups
            .Where(g => g.PlatformId == key.PlatformId)
            .ToListAsync(cancellationToken);
        Dictionary<int, LiftingSession> sessions = await dbContext.Set<LiftingSession>()
            .AsNoTracking()
            .Where(s => s.MeetId == key.Meet.MeetId)
            .ToDictionaryAsync(s => s.LiftingSessionId, cancellationToken);
        List<int> groupIds = [.. platformGroups.Select(g => g.LiftingGroupId)];
        List<Participation> lifters = await participations
            .Where(p => p.MeetId == key.Meet.MeetId && p.LiftingGroupId != null && groupIds.Contains(p.LiftingGroupId.Value))
            .ToListAsync(cancellationToken);

        IQueryable<PlatformAction> actions = dbContext.Set<PlatformAction>().Where(a => a.PlatformId == key.PlatformId);
        List<PlatformAction> platformActions = await (track ? actions : actions.AsNoTracking()).ToListAsync(cancellationToken);

        return new LivePlatform(key, platform, platformGroups, sessions, lifters, platformActions);
    }

    private async Task<DateTime?> StartOfAsync(LivePlatformKey key, int sessionId, CancellationToken cancellationToken)
    {
        MeetTimetable timetable = await MeetTimetable.LoadAsync(dbContext, key.Meet.MeetId, key.Meet.Category.GetDisciplines().Count, cancellationToken);

        return timetable.For(sessionId)?.StartsAt;
    }
}
