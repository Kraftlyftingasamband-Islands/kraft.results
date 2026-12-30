using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Nominations.GetRegistered;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.Schedule;

// The meet page's "Dagskrá" (DOMAIN.md § Schedule). Groups list the same rows as "Skráðir keppendur", also once the meet
// has results; empty groups are hidden, and so are sessions with none left.
internal sealed class GetMeetScheduleHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result<MeetSchedule>> Handle(string slug, CancellationToken cancellationToken)
    {
        Meet? meet = await dbContext.Set<Meet>()
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Slug == slug, cancellationToken);

        if (meet is null)
        {
            return MeetErrors.MeetNotFound;
        }

        if (!meet.IsSchedulePublished && MeetOperatorAccess.ForMeet(httpContextService, meet.Days, timeProvider).IsFailure)
        {
            return PreparationErrors.ScheduleNotPublished;
        }

        if (meet.IsInternational)
        {
            return PreparationErrors.InternationalMeet;
        }

        List<RegisteredLifterEntry> lifters = await new RegisteredLifterList(dbContext).RegistrationsAndParticipationsAsync(meet, cancellationToken);

        Dictionary<int, int> platformNumbers = await dbContext.Set<Platform>()
            .AsNoTracking()
            .Where(p => p.MeetId == meet.MeetId)
            .ToDictionaryAsync(p => p.PlatformId, p => p.Number, cancellationToken);

        List<LiftingGroup> groups = await dbContext.Set<LiftingGroup>()
            .AsNoTracking()
            .Where(g => g.MeetId == meet.MeetId)
            .OrderBy(g => g.Number)
            .ToListAsync(cancellationToken);

        List<LiftingSession> sessions = await dbContext.Set<LiftingSession>()
            .AsNoTracking()
            .Where(s => s.MeetId == meet.MeetId)
            .OrderBy(s => s.Number)
            .ToListAsync(cancellationToken);

        HashSet<int> groupIds = [.. groups.Select(g => g.LiftingGroupId)];
        ILookup<int?, MeetRegisteredLifter> lifterByGroup = lifters.ToLookup<RegisteredLifterEntry, int?, MeetRegisteredLifter>(
            e => e.LiftingGroupId is int id && groupIds.Contains(id) ? id : null,
            e => e.Lifter);
        List<MeetRegisteredLifter> everyone = [.. lifters.Select(e => e.Lifter)];

        Dictionary<int, int> liftersByGroup = groups.ToDictionary(g => g.LiftingGroupId, g => lifterByGroup[g.LiftingGroupId].Count());
        IReadOnlyList<Discipline> disciplines = meet.Category.GetDisciplines();
        MeetTimetable timetable = new(sessions, groups, liftersByGroup, disciplines.Count);
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        IReadOnlyDictionary<int, MovedStart> movedStarts = meet.Days.IsOngoingOn(today)
            ? await MovedStarts.LoadAsync(dbContext, meet.MeetId, sessions, groups, timetable, disciplines, today, cancellationToken)
            : new Dictionary<int, MovedStart>();

        return new MeetSchedule(
            meet.SchedulePublishedAt,
            meet.ScheduleUpdatedAt,
            platformNumbers.Count,
            meet.Days.ToList(),
            sessions.Select(ToSession).Where(s => s.Groups.Count > 0).ToList(),
            [.. lifterByGroup[null]]);

        MeetScheduleSession ToSession(LiftingSession session)
        {
            SessionTimes? times = timetable.For(session);
            MovedStart? moved = movedStarts.GetValueOrDefault(session.LiftingSessionId);
            TimeSpan delay = moved is not null && times is not null ? moved.Start - times.StartsAt : TimeSpan.Zero;

            return new MeetScheduleSession(
                session.LiftingSessionId,
                session.Number,
                session.Day,
                times?.WeighInFrom,
                times is { IsSuggested: true },
                times?.WeighInTo,
                times?.StartsAt,
                times?.ExpectedEnd,
                moved?.Start,
                moved?.IsEstimate ?? false,
                [
                    .. groups
                        .Where(g => g.LiftingSessionId == session.LiftingSessionId && lifterByGroup[g.LiftingGroupId].Any())
                        .Select(g => ToGroup(g, times, delay)),
                ]);
        }

        MeetScheduleGroup ToGroup(LiftingGroup group, SessionTimes? times, TimeSpan delay)
        {
            List<MeetRegisteredLifter> inGroup = [.. lifterByGroup[group.LiftingGroupId]];
            return new MeetScheduleGroup(group.Number, platformNumbers[group.PlatformId], GroupDescription.For(inGroup, everyone), times?.EstimatedStartOf(group) + delay, inGroup);
        }
    }
}
