using System.Globalization;
using System.Linq.Expressions;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Participations;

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
        int activeFromYear = ActiveAthleteRule.ActiveFromYear(today);
        DateTime activeFrom = ActiveAthleteRule.ActiveFrom(today);
        Expression<Func<Participation, bool>> competed = Competed.On(today);

        List<ActiveAthleteRow> rows = await _dbContext.Set<Athlete>()
            .WithCurrentClub(DateOnly.FromDateTime(today))
            .Where(ActiveAthleteRule.On(today))
            .Select(x => new ActiveAthleteRow(
                x.Athlete.Slug,
                x.Athlete.Firstname + " " + x.Athlete.Lastname,
                x.Athlete.DateOfBirth != null && x.Athlete.DateOfBirth.Value.Year > 1 ? x.Athlete.DateOfBirth : null,
                x.Athlete.Gender == "f" ? "f" : "m",
                x.Club != null ? x.Club.Title : null,
                x.Club != null ? x.Club.Slug : null,
                x.Athlete.Participations.Count,
                x.Athlete.Participations.AsQueryable()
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

        List<string> names = await _dbContext.Set<Athlete>()
            .Select(x => x.Firstname + " " + x.Lastname)
            .ToListAsync(cancellationToken);

        List<AthleteLetterCount> letters = names
            .Select(AthleteNameSearch.Initial)
            .Where(x => x.Length > 0)
            .GroupBy(x => x, StringComparer.Ordinal)
            .OrderBy(g => g.Key, NameComparer)
            .Select(g => new AthleteLetterCount(g.Key, g.Count()))
            .ToList();

        return new AthletesOverview(activeFromYear, athletes, names.Count, letters);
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
