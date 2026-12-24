using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.WebApi.Features.Meets.GetOverview;

internal sealed class GetMeetOverviewHandler(ResultsDbContext dbContext)
{
    private const int LatestResultsCount = 10;

    public async Task<MeetOverview> Handle(MeetScope scope, CancellationToken cancellationToken)
    {
        DateTime today = DateTime.UtcNow.Date;
        DateOnly todayDate = DateOnly.FromDateTime(today);

        // A meet's last day is its end date, or its start date when the end date is unset
        // (stored as 0001-01-01 or as the start date), so "last day >= today" is
        // "StartDate >= today || EndDate >= today". DOMAIN.md § Ongoing meet.
        List<MeetSummary> calendar = await dbContext.Set<Meet>()
            .InScope(scope)
            .Where(m => m.PublishedInCalendar)
            .Where(m => m.StartDate >= today || m.EndDate >= today)
            .OrderBy(m => m.StartDate)
            .ThenBy(m => m.MeetId)
            .ToMeetSummariesAsync(dbContext, todayDate, cancellationToken);

        List<MeetSummary> upcoming = calendar
            .OrderByDescending(m => m.IsOngoing)
            .ToList();

        List<MeetSummary> latestResults = await dbContext.Set<Meet>()
            .InScope(scope)
            .Where(m => m.StartDate < today && m.EndDate < today)
            .NewestWithPublishedResults()
            .Take(LatestResultsCount)
            .ToMeetSummariesAsync(dbContext, todayDate, cancellationToken);

        return new MeetOverview(upcoming, latestResults);
    }
}
