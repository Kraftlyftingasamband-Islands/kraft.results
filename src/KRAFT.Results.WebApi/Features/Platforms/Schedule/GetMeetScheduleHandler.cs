using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Nominations.GetRegistered;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.Schedule;

// The meet page's "Dagskrá" (DOMAIN.md § Schedule). Groups list the same rows as "Skráðir keppendur", also once the meet
// has results; empty groups are hidden.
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

        HashSet<int> groupIds = [.. groups.Select(g => g.LiftingGroupId)];
        ILookup<int?, MeetRegisteredLifter> lifterByGroup = lifters.ToLookup<RegisteredLifterEntry, int?, MeetRegisteredLifter>(
            e => e.LiftingGroupId is int id && groupIds.Contains(id) ? id : null,
            e => e.Lifter);
        List<MeetRegisteredLifter> everyone = [.. lifters.Select(e => e.Lifter)];

        List<MeetScheduleGroup> scheduled = groups
            .Where(g => lifterByGroup[g.LiftingGroupId].Any())
            .Select(g =>
            {
                List<MeetRegisteredLifter> inGroup = [.. lifterByGroup[g.LiftingGroupId]];
                return new MeetScheduleGroup(g.Number, platformNumbers[g.PlatformId], g.DayPart, GroupDescription.For(inGroup, everyone), g.Times, inGroup);
            })
            .ToList();

        return new MeetSchedule(
            meet.SchedulePublishedAt,
            meet.ScheduleUpdatedAt,
            platformNumbers.Count,
            scheduled,
            [.. lifterByGroup[null]]);
    }
}
