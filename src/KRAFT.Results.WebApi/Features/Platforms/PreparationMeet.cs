using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

// A domestic meet whose preparation the caller may see and change (DOMAIN.md § Groups and platforms).
internal sealed record class PreparationMeet(Meet Meet)
{
    internal int MeetId => Meet.MeetId;

    internal int MaxGroupSize => Meet.Category == MeetCategory.Benchpress ? GroupProposal.MaxBenchpressGroupSize : GroupProposal.MaxGroupSize;

    internal static async Task<Result<PreparationMeet>> FindAsync(
        ResultsDbContext dbContext,
        IHttpContextService httpContextService,
        TimeProvider timeProvider,
        string slug,
        CancellationToken cancellationToken)
    {
        Meet? meet = await dbContext.Set<Meet>()
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Slug == slug, cancellationToken);

        if (meet is null)
        {
            return MeetErrors.MeetNotFound;
        }

        Result<MeetOperatorAccess> access = MeetOperatorAccess.ForMeet(httpContextService, meet.Days, timeProvider);

        if (access.IsFailure)
        {
            return access.Error;
        }

        if (meet.IsInternational)
        {
            return PreparationErrors.InternationalMeet;
        }

        return new PreparationMeet(meet);
    }

    internal MeetTimetable Timetable(IReadOnlyList<LiftingGroup> groups, IEnumerable<PreparationLifterRow> lifters) =>
        new(
            groups,
            lifters.Where(l => l.LiftingGroupId is not null).GroupBy(l => l.LiftingGroupId!.Value).ToDictionary(g => g.Key, g => g.Count()),
            Meet.Category.GetDisciplines().Count);

    // A change under the preparation that a public schedule shows moves its "Síðast uppfært" stamp.
    internal async Task TouchScheduleAsync(ResultsDbContext dbContext, DateTime now, CancellationToken cancellationToken)
    {
        if (!Meet.IsSchedulePublished)
        {
            return;
        }

        Meet tracked = await dbContext.Set<Meet>().FirstAsync(m => m.MeetId == MeetId, cancellationToken);
        tracked.TouchSchedule(now);
    }

    // Lots are drawn and groups proposed only once the list of lifters is final.
    internal bool IsRegistrationOpenOn(DateOnly today) => Meet.RegistrationWindow.IsOpenOn(today);
}
