using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Meets.Get;

internal sealed class GetMeetsHandler(ResultsDbContext dbContext)
{
    public async Task<List<MeetSummary>> Handle(int? year, string? search, MeetScope scope, CancellationToken cancellationToken)
    {
        IQueryable<Meet> query = dbContext.Set<Meet>().InScope(scope);

        if (year is not null && year > 0)
        {
            query = query.Where(x => x.StartDate.Year == year);
        }

        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow.Date);

        if (string.IsNullOrWhiteSpace(search))
        {
            return await query
                .OrderBy(x => x.StartDate)
                .ThenBy(x => x.MeetId)
                .ToMeetSummariesAsync(dbContext, today, cancellationToken);
        }

        return await Matching(query, search.Trim())
            .OrderByDescending(x => x.StartDate)
            .ThenByDescending(x => x.MeetId)
            .ToMeetSummariesAsync(dbContext, today, cancellationToken);
    }

    private static IQueryable<Meet> Matching(IQueryable<Meet> query, string search)
    {
        // The slug drops Icelandic letters and accents, so "islandsmeistaramot" finds "Íslandsmeistaramót".
        // Slug.Create maps only lower-case 'ð', hence the lower-casing first.
        string slug = Slug.Create(search.ToLowerInvariant()).Value;

        if (slug.Length == 0)
        {
            return query.Where(x => x.Title.Contains(search) || (x.Location != null && x.Location.Contains(search)));
        }

        return query.Where(x =>
            x.Title.Contains(search)
            || (x.Location != null && x.Location.Contains(search))
            || x.Slug.Contains(slug));
    }
}
