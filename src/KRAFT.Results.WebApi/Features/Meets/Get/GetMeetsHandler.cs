using KRAFT.Results.Contracts.Meets;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.Get;

internal sealed class GetMeetsHandler(ResultsDbContext dbContext)
{
    public async Task<List<MeetSummary>> Handle(int? year, string? search, CancellationToken cancellationToken)
    {
        IQueryable<Meet> query = dbContext.Set<Meet>();

        if (year is not null && year > 0)
        {
            query = query.Where(x => x.StartDate.Year == year);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            string trimmedSearch = search.Trim();
            query = query.Where(x => x.Title.Contains(trimmedSearch));
        }

        List<MeetProjection> raw = await query
            .OrderBy(x => x.StartDate)
            .ThenBy(x => x.MeetId)
            .Select(x => new MeetProjection(
                x.Slug,
                x.Title,
                x.Location,
                DateOnly.FromDateTime(x.StartDate),
                DateOnly.FromDateTime(x.EndDate),
                x.Category,
                x.IsRaw,
                x.IsInternational,
                x.Participations.Count))
            .ToListAsync(cancellationToken);

        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow.Date);

        return raw
            .Select(x => x.ToMeetSummary(today))
            .ToList();
    }
}
