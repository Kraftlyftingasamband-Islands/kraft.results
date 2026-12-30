using KRAFT.Results.WebApi.Abstractions;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

// A meet's sessions and their groups, tracked for a change to them (DOMAIN.md § Groups and platforms). Every change drops
// the sessions left without a group and numbers sessions and groups again, so the numbers are always the lifting order.
internal sealed class MeetSessions
{
    internal const int ProposedGroupsPerSession = 2;

    private const int MaxGroupsPerPlatform = 3;

    private readonly ResultsDbContext _dbContext;
    private readonly int _meetId;
    private List<LiftingSession> _sessions;
    private List<LiftingGroup> _groups;

    private MeetSessions(ResultsDbContext dbContext, int meetId, List<LiftingSession> sessions, List<LiftingGroup> groups)
    {
        _dbContext = dbContext;
        _meetId = meetId;
        _sessions = sessions;
        _groups = groups;
    }

    internal static async Task<MeetSessions> LoadAsync(ResultsDbContext dbContext, int meetId, CancellationToken cancellationToken)
    {
        List<LiftingSession> sessions = await dbContext.Set<LiftingSession>()
            .Where(s => s.MeetId == meetId)
            .OrderBy(s => s.Number)
            .ToListAsync(cancellationToken);

        List<LiftingGroup> groups = await dbContext.Set<LiftingGroup>()
            .Where(g => g.MeetId == meetId)
            .OrderBy(g => g.Number)
            .ToListAsync(cancellationToken);

        return new MeetSessions(dbContext, meetId, sessions, groups);
    }

    internal LiftingGroup? FindGroup(int groupId) => _groups.Find(g => g.LiftingGroupId == groupId);

    // "Bæta við holli": the last session takes the group while it has fewer than two on the platform.
    internal LiftingGroup AddGroup(int platformId, DateOnly firstDay)
    {
        LiftingSession? last = _sessions.LastOrDefault();
        LiftingSession session = last is not null && GroupsOn(platformId, last).Count() < ProposedGroupsPerSession
            ? last
            : InsertSession(_sessions.Count, last?.Day ?? firstDay);

        LiftingGroup group = LiftingGroup.Create(platformId, session, _groups.Count + 1);
        _dbContext.Set<LiftingGroup>().Add(group);
        _groups.Add(group);
        Renumber();
        return group;
    }

    // The group goes last in the session. Null makes a new session on the same day, directly after the group's own.
    internal Result MoveGroup(LiftingGroup group, int platformId, int? sessionId)
    {
        LiftingSession? target = sessionId is int id
            ? _sessions.Find(s => s.LiftingSessionId == id)
            : InsertSession(_sessions.IndexOf(group.Session) + 1, group.Session.Day);

        if (target is null)
        {
            return PreparationErrors.SessionNotFound;
        }

        if (target == group.Session && platformId == group.PlatformId)
        {
            return Result.Success();
        }

        if (GroupsOn(platformId, target).Count(g => g != group) >= MaxGroupsPerPlatform)
        {
            return PreparationErrors.SessionFull;
        }

        group.MoveTo(platformId, target);
        _groups.Remove(group);
        _groups.Add(group);
        Renumber();
        return Result.Success();
    }

    internal void RemoveGroup(LiftingGroup group)
    {
        _dbContext.Set<LiftingGroup>().Remove(group);
        _groups.Remove(group);
        Renumber();
    }

    // Moved to a later day a session becomes that day's first, moved to an earlier day its last. A typed weigh-in start
    // must fall between those of the sessions next to it on the day, and never moves the session past them.
    internal Result ChangeSession(int sessionId, DateOnly day, TimeOnly? weighInFrom, IReadOnlyDictionary<int, int> liftersByGroup, int lifts)
    {
        LiftingSession? session = _sessions.Find(s => s.LiftingSessionId == sessionId);

        if (session is null)
        {
            return PreparationErrors.SessionNotFound;
        }

        session.MoveTo(day);
        session.WeighInAt(weighInFrom);
        _sessions = [.. _sessions.OrderBy(s => s.Day)];
        Renumber();

        return session.TypedWeighInFrom is DateTime typed && !IsInOrder(session, typed, new MeetTimetable(_sessions, _groups, liftersByGroup, lifts))
            ? PreparationErrors.SessionsOutOfOrder
            : Result.Success();
    }

    private bool IsInOrder(LiftingSession session, DateTime weighInFrom, MeetTimetable timetable)
    {
        int index = _sessions.IndexOf(session);
        LiftingSession? before = _sessions.ElementAtOrDefault(index - 1);
        LiftingSession? after = _sessions.ElementAtOrDefault(index + 1);

        return !(before?.Day == session.Day && timetable.For(before)?.WeighInFrom >= weighInFrom)
            && !(after?.Day == session.Day && after.TypedWeighInFrom <= weighInFrom);
    }

    private IEnumerable<LiftingGroup> GroupsOn(int platformId, LiftingSession session) =>
        _groups.Where(g => g.PlatformId == platformId && g.Session == session);

    private LiftingSession InsertSession(int index, DateOnly day)
    {
        LiftingSession session = LiftingSession.Create(_meetId, index + 1, day);
        _sessions.Insert(index, session);
        return session;
    }

    private void Renumber()
    {
        ILookup<LiftingSession, LiftingGroup> groupsBySession = _groups.ToLookup(g => g.Session);

        // EF Core must see a moved group in its new session first, or removing the emptied one severs the group from it.
        _dbContext.ChangeTracker.DetectChanges();
        _dbContext.Set<LiftingSession>().RemoveRange(_sessions.Where(s => !groupsBySession.Contains(s)));
        _sessions = [.. _sessions.Where(groupsBySession.Contains)];
        _groups = [.. _sessions.SelectMany(s => groupsBySession[s])];

        for (int i = 0; i < _sessions.Count; i++)
        {
            _sessions[i].Renumber(i + 1);
        }

        for (int i = 0; i < _groups.Count; i++)
        {
            _groups[i].Renumber(i + 1);
        }
    }
}
