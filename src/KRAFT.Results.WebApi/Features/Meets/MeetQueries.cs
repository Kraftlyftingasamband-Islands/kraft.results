using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Nominations;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets;

internal static class MeetQueries
{
    // DOMAIN.md § Dashboard eligibility for past meets.
    internal static IOrderedQueryable<Meet> EligiblePast(this IQueryable<Meet> meets, DateTime today) =>
        meets
            .Where(m => m.StartDate <= today)
            .NewestWithPublishedResults();

    // DOMAIN.md § Dashboard eligibility for past meets: published and has actual results.
    // Callers add their own date filter.
    internal static IOrderedQueryable<Meet> NewestWithPublishedResults(this IQueryable<Meet> meets) =>
        meets
            .Where(m => m.PublishedResults)
            .Where(m => m.Participations.Any(p => p.Attempts.Count > 0))
            .OrderByDescending(m => m.StartDate)
            .ThenByDescending(m => m.MeetId);

    // DOMAIN.md § Domestic and international meets.
    internal static IQueryable<Meet> InScope(this IQueryable<Meet> meets, MeetScope scope) => scope switch
    {
        MeetScope.Domestic => meets.Where(m => !m.IsInternational),
        MeetScope.International => meets.Where(m => m.IsInternational),
        _ => meets,
    };

    internal static async Task<List<MeetSummary>> ToMeetSummariesAsync(
        this IQueryable<Meet> meets,
        DbContext dbContext,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        List<MeetProjection> raw = await meets
            .Select(m => new MeetProjection(
                m.Slug,
                m.Title,
                m.Location,
                DateOnly.FromDateTime(m.StartDate),
                DateOnly.FromDateTime(m.EndDate),
                m.Category,
                m.IsRaw,
                m.IsInternational,
                m.Participations.Count,
                m.AgeGroups,
                m.RegistrationOpensOn,
                m.Participations.Any(p => p.Attempts.Count > 0),
                dbContext.ActiveNominations()
                    .Count(n => n.MeetId == m.MeetId && !m.Participations.Any(p => p.AthleteId == n.AthleteId))))
            .ToListAsync(cancellationToken);

        return raw
            .Select(m => m.ToMeetSummary(today))
            .ToList();
    }
}
