using System.Globalization;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.Get;

internal sealed class GetMeetPreparationHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    private const int Unplaced = 0;

    private static readonly StringComparer IcelandicOrder = StringComparer.Create(new CultureInfo("is-IS"), ignoreCase: true);

    public async Task<Result<MeetPreparation>> Handle(string slug, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        bool isRegistrationOpen = meet.IsRegistrationOpenOn(today);

        List<PreparationLifterRow> lifters = await PreparationLifters.ReadAsync(dbContext, meet.MeetId, cancellationToken);

        List<Platform> platforms = await dbContext.Set<Platform>()
            .AsNoTracking()
            .Where(p => p.MeetId == meet.MeetId)
            .OrderBy(p => p.Number)
            .ToListAsync(cancellationToken);

        List<LiftingGroup> groups = await dbContext.Set<LiftingGroup>()
            .AsNoTracking()
            .Where(g => g.MeetId == meet.MeetId)
            .OrderBy(g => g.Number)
            .ToListAsync(cancellationToken);

        bool lotsLocked = await LotDraw.IsLockedAsync(dbContext, meet.MeetId, cancellationToken);
        Dictionary<int, int> platformNumbers = platforms.ToDictionary(p => p.PlatformId, p => p.Number);
        HashSet<int> groupIds = [.. groups.Select(g => g.LiftingGroupId)];
        ILookup<int, PreparationLifterRow> lifterByGroup = lifters.ToLookup(l => l.LiftingGroupId is int id && groupIds.Contains(id) ? id : Unplaced);

        return new MeetPreparation(
            meet.Meet.Slug,
            meet.Meet.Title,
            isRegistrationOpen,
            meet.Meet.RegistrationOpensOn is null ? null : RegistrationDeadlines.For(DateOnly.FromDateTime(meet.Meet.StartDate)).RegistrationCloses,
            meet.MaxGroupSize,
            lifters.Any(l => l.LotNo is not null),
            !isRegistrationOpen && !lotsLocked,
            [.. platforms.Select(p => new PreparationPlatform(p.PlatformId, p.Number, groups.Any(g => g.PlatformId == p.PlatformId)))],
            groups
                .Select(g => new PreparationGroup(g.LiftingGroupId, g.Number, g.PlatformId, platformNumbers[g.PlatformId], g.DayPart, InOrder(lifterByGroup[g.LiftingGroupId]), g.Times))
                .ToList(),
            InOrder(lifterByGroup[Unplaced]),
            DateOnly.FromDateTime(meet.Meet.StartDate),
            meet.Meet.SchedulePublishedAt,
            meet.Meet.ScheduleUpdatedAt,
            meet.Timetable(groups, lifters).ExpectedEnd);
    }

    private static List<PreparationLifter> InOrder(IEnumerable<PreparationLifterRow> lifters) =>
        lifters
            .OrderBy(l => l.Class, LifterClass.Order)
            .ThenBy(l => l.LotNo is null)
            .ThenBy(l => l.LotNo)
            .ThenBy(l => l.Name, IcelandicOrder)
            .Select(l => new PreparationLifter(l.Slug, l.Name, l.LotNo, l.Class.Key, l.Class.Label))
            .ToList();
}
