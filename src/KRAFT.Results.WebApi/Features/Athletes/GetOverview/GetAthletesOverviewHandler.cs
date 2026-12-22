using System.Globalization;
using System.Linq.Expressions;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.GetOverview;

internal sealed class GetAthletesOverviewHandler
{
    private static readonly StringComparer NameComparer = StringComparer.Create(new CultureInfo("is-IS"), ignoreCase: false);

    private readonly ResultsDbContext _dbContext;

    public GetAthletesOverviewHandler(ResultsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<AthletesOverview> Handle(CancellationToken cancellationToken)
    {
        DateTime today = DateTime.UtcNow.Date;
        int activeFromYear = today.Year - 1;
        DateTime activeFrom = new(activeFromYear, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
        Expression<Func<Participation, bool>> competed = Competed.On(today);

        // Active: competed in the current or previous calendar year, and Icelandic by nationality
        // or by current club (DOMAIN.md § Active athlete).
        List<ActiveAthleteRow> rows = await _dbContext.Set<Athlete>()
            .Where(x => x.Country == Country.Iceland || (x.Club != null && x.Club.Country == Country.Iceland))
            .Where(x => x.Participations.AsQueryable().Where(competed).Any(p => p.Meet.StartDate >= activeFrom))
            .Select(x => new ActiveAthleteRow(
                x.Slug,
                x.Firstname + " " + x.Lastname,
                x.DateOfBirth != null && x.DateOfBirth.Value.Year > 1 ? x.DateOfBirth : null,
                x.Gender == "f" ? "f" : "m",
                x.Club != null ? x.Club.Title : null,
                x.Club != null ? x.Club.Slug : null,
                x.Participations.Count,
                x.Participations.AsQueryable()
                    .Where(competed)
                    .Where(p => !p.Disqualified && p.Meet.StartDate >= activeFrom)
                    .Select(p => new RecentResult(p.WeightCategory.Slug, p.WeightCategory.Title, p.WeightCategory.MaxWeight, p.Meet.StartDate, p.ParticipationId))
                    .ToList()))
            .ToListAsync(cancellationToken);

        List<ActiveAthlete> athletes = rows
            .Select(x => x with { Name = AthleteNameSearch.CollapseWhitespace(x.Name) })
            .OrderBy(x => x.Name, NameComparer)
            .ThenBy(x => x.DateOfBirth)
            .ThenBy(x => x.Slug, StringComparer.Ordinal)
            .Select(x => new ActiveAthlete(
                x.Slug,
                x.Name,
                x.DateOfBirth?.Year,
                x.Gender,
                x.Club,
                x.ClubSlug,
                x.ParticipationCount,
                RecentWeightCategories(x.RecentResults)))
            .ToList();

        return new AthletesOverview(activeFromYear, athletes);
    }

    private static List<ActiveAthleteWeightCategory> RecentWeightCategories(List<RecentResult> results) =>
        results
            .GroupBy(r => r.Slug, StringComparer.Ordinal)
            .OrderByDescending(g => g.Max(r => r.StartDate))
            .ThenByDescending(g => g.Max(r => r.ParticipationId))
            .Select(g => g.First())
            .Select(r => new ActiveAthleteWeightCategory(r.Slug, r.Title, r.MaxWeight))
            .ToList();

    private sealed record ActiveAthleteRow(
        string Slug,
        string Name,
        DateOnly? DateOfBirth,
        string Gender,
        string? Club,
        string? ClubSlug,
        int ParticipationCount,
        List<RecentResult> RecentResults);

    private sealed record RecentResult(string Slug, string Title, decimal MaxWeight, DateTime StartDate, int ParticipationId);
}
