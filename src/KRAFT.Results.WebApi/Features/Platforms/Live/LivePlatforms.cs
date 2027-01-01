using KRAFT.Results.Contracts;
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

    // When the lifter's session starts.
    internal async Task<SessionStart?> SessionStartAsync(LivePlatformKey key, Participation participation, CancellationToken cancellationToken)
    {
        int sessionId = await dbContext.Set<LiftingGroup>()
            .Where(g => g.LiftingGroupId == participation.LiftingGroupId)
            .Select(g => g.LiftingSessionId)
            .FirstAsync(cancellationToken);
        IReadOnlyDictionary<int, SessionStart> starts = await StartsAsync(key, cancellationToken);
        return starts.GetValueOrDefault(sessionId);
    }

    // The start a platform's state may wait for; the timetable is loaded only before a session's first lift.
    internal async Task<SessionStart?> AwaitedStartAsync(LivePlatform live, CancellationToken cancellationToken) =>
        live.SessionBeforeItsFirstLift is int sessionId
            ? (await StartsAsync(live.Key, cancellationToken)).GetValueOrDefault(sessionId)
            : null;

    internal async Task<DisplayStarts> DisplayStartsAsync(LivePlatform live, CancellationToken cancellationToken)
    {
        int? awaited = live.SessionBeforeItsFirstLift;
        int? next = live.LaterSessionOfNextGroup;

        if (awaited is null && next is null)
        {
            return new DisplayStarts(null, null);
        }

        IReadOnlyDictionary<int, SessionStart> starts = await StartsAsync(live.Key, cancellationToken);

        return new DisplayStarts(
            awaited is int awaitedId ? starts.GetValueOrDefault(awaitedId) : null,
            next is int nextId ? starts.GetValueOrDefault(nextId) : null);
    }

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

    // The starts of the meet's sessions by session id; a session without a start is left out. A suggested or moved start
    // needs the groups and lifters of every platform.
    private async Task<IReadOnlyDictionary<int, SessionStart>> StartsAsync(LivePlatformKey key, CancellationToken cancellationToken)
    {
        int meetId = key.Meet.MeetId;
        IReadOnlyList<Discipline> disciplines = key.Meet.Category.GetDisciplines();
        List<LiftingSession> sessions = await dbContext.Set<LiftingSession>()
            .AsNoTracking()
            .Where(s => s.MeetId == meetId)
            .ToListAsync(cancellationToken);
        List<LiftingGroup> groups = await dbContext.Set<LiftingGroup>()
            .AsNoTracking()
            .Where(g => g.MeetId == meetId)
            .ToListAsync(cancellationToken);
        Dictionary<int, int> liftersByGroup = await PreparationLifters.CountByGroupAsync(dbContext, meetId, cancellationToken);
        MeetTimetable timetable = new(sessions, groups, liftersByGroup, disciplines.Count);
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        IReadOnlyDictionary<int, MovedStart> moved = await MovedStarts.LoadMovedStartsAsync(dbContext, meetId, sessions, groups, timetable, disciplines, today, cancellationToken);
        Dictionary<int, SessionStart> starts = [];

        foreach (LiftingSession session in sessions)
        {
            if (timetable.For(session) is SessionTimes times)
            {
                starts[session.LiftingSessionId] = new SessionStart(times.StartsAt, moved.GetValueOrDefault(session.LiftingSessionId));
            }
        }

        return starts;
    }
}
