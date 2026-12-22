using KRAFT.Results.Contracts.Meets;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.GetYears;

internal sealed class GetMeetYearsHandler(ResultsDbContext dbContext)
{
    public async Task<MeetYears> Handle(CancellationToken cancellationToken)
    {
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow.Date);

        // Every meet counts, as on the year page (GET /meets?year=), so a year's count matches its list.
        List<MeetYearCount> years = await dbContext.Set<Meet>()
            .GroupBy(m => m.StartDate.Year)
            .OrderBy(g => g.Key)
            .Select(g => new MeetYearCount(g.Key, g.Count()))
            .ToListAsync(cancellationToken);

        return new MeetYears(years, today);
    }
}
