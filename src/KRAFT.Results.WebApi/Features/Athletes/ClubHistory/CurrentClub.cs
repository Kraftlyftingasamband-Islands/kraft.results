using KRAFT.Results.WebApi.Features.Clubs;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

// An athlete's current club is the club of their latest club-history entry starting on or before
// the given day (DOMAIN.md § Club history).
internal static class CurrentClub
{
    internal static DateOnly Today() => DateOnly.FromDateTime(DateTime.UtcNow);

    internal static IQueryable<AthleteWithCurrentClub> WithCurrentClub(this IQueryable<Athlete> athletes, DateOnly today) =>
        athletes.Select(a => new AthleteWithCurrentClub
        {
            Athlete = a,
            Club = a.ClubHistory
                .Where(e => e.StartDate <= today)
                .OrderByDescending(e => e.StartDate)
                .Select(e => e.Club)
                .FirstOrDefault(),
        });
}
