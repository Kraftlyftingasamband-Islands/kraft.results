using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms.Live;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

// Where in a meet lifting has started, and the saved openers that locks in the weigh-in form (DOMAIN.md § Weigh-in).
internal sealed class PlatformStart
{
    internal const short OpeningRound = 1;

    private readonly IReadOnlyList<Discipline> _contested;
    private readonly Dictionary<int, GroupPlace> _groups;
    private readonly HashSet<Start> _starts;

    private PlatformStart(IReadOnlyList<Discipline> contested, Dictionary<int, GroupPlace> groups, HashSet<Start> starts)
    {
        _contested = contested;
        _groups = groups;
        _starts = starts;
    }

    // A session has started on a platform once a lifter still in it has been called, marked or skipped there and that is
    // not undone. The press counts for the session it was made in, so a lifter moved to another session starts nothing there.
    internal static async Task<PlatformStart> LoadAsync(ResultsDbContext dbContext, PreparationMeet meet, CancellationToken cancellationToken)
    {
        Dictionary<int, GroupPlace> groups = await dbContext.Set<LiftingGroup>()
            .Where(g => g.MeetId == meet.MeetId)
            .Join(
                dbContext.Set<Platform>(),
                g => g.PlatformId,
                p => p.PlatformId,
                (g, p) => new { g.LiftingGroupId, Place = new GroupPlace(new Start(g.LiftingSessionId, g.PlatformId), p.Number) })
            .ToDictionaryAsync(g => g.LiftingGroupId, g => g.Place, cancellationToken);

        List<Start> starts = await dbContext.Set<PlatformAction>()
            .Where(a => a.UndoneAt == null
                && (a.Kind == PlatformActionKind.BarReady || a.Kind == PlatformActionKind.Mark || a.Kind == PlatformActionKind.Skip))
            .Join(
                dbContext.Set<Participation>().Where(p => p.MeetId == meet.MeetId),
                a => a.ParticipationId,
                p => p.ParticipationId,
                (a, p) => new { a.PlatformId, a.LiftingSessionId, p.LiftingGroupId })
            .Join(
                dbContext.Set<LiftingGroup>(),
                a => new { GroupId = a.LiftingGroupId, SessionId = a.LiftingSessionId },
                g => new { GroupId = (int?)g.LiftingGroupId, SessionId = (int?)g.LiftingSessionId },
                (a, g) => new { g.LiftingSessionId, a.PlatformId })
            .Distinct()
            .Select(s => new Start(s.LiftingSessionId, s.PlatformId))
            .ToListAsync(cancellationToken);

        return new PlatformStart(meet.Meet.Category.GetDisciplines(), groups, [.. starts]);
    }

    // The number of the group's platform when the group's session has started on it.
    internal int? StartedPlatform(int? groupId) =>
        groupId is int id && _groups.TryGetValue(id, out GroupPlace? place) && _starts.Contains(place.Start) ? place.PlatformNumber : null;

    // The contested lifts, in lift order, whose saved opener is locked: all of them once the group's session has started
    // on its platform, and else those the lifter has an attempt in round 1 of.
    internal IReadOnlyList<Discipline> LockedOpeners(int? groupId, IEnumerable<Discipline> saved, IReadOnlyCollection<Discipline> lifted)
    {
        bool hasStarted = StartedPlatform(groupId) is not null;

        return [.. saved.Where(d => _contested.Contains(d) && (hasStarted || lifted.Contains(d))).Order()];
    }

    private sealed record class Start(int SessionId, int PlatformId);

    private sealed record class GroupPlace(Start Start, int PlatformNumber);
}
