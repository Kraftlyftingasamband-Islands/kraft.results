using System.Globalization;

using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

// A meet's lifters for its preparation: every active registration and every participation without one. A lifter with a
// participation is in the class body weight gave and the group the participation holds; the registration's lot number
// counts (DOMAIN.md § Lot number).
internal static class PreparationLifters
{
    private static readonly StringComparer IcelandicOrder = StringComparer.Create(new CultureInfo("is-IS"), ignoreCase: true);

    internal static async Task<List<PreparationLifterRow>> ReadAsync(ResultsDbContext dbContext, int meetId, CancellationToken cancellationToken)
    {
        List<ClassRow> registrations = await dbContext.ActiveNominations()
            .Where(n => n.MeetId == meetId)
            .Join(dbContext.Set<AgeCategory>(), n => n.AgeCategoryId, c => c.AgeCategoryId, (n, c) => new { Nomination = n, AgeCategory = c })
            .Join(
                dbContext.Set<WeightCategory>(),
                x => x.Nomination.WeightCategoryId,
                w => w.WeightCategoryId,
                (x, w) => new ClassRow(x.Nomination.AthleteId, x.AgeCategory.Slug, w.WeightCategoryId, w.Title, w.MaxWeight, x.Nomination.LotNo, x.Nomination.LiftingGroupId))
            .ToListAsync(cancellationToken);

        List<ClassRow> participations = await dbContext.Set<Participation>()
            .Where(p => p.MeetId == meetId)
            .Select(p => new ClassRow(p.AthleteId, p.AgeCategory.Slug, p.WeightCategoryId, p.WeightCategory.Title, p.WeightCategory.MaxWeight, p.LotNo, p.LiftingGroupId))
            .ToListAsync(cancellationToken);

        Dictionary<int, ClassRow> registrationByAthlete = registrations.ToDictionary(r => r.AthleteId);
        Dictionary<int, ClassRow> participationByAthlete = participations.ToDictionary(p => p.AthleteId);
        List<int> athleteIds = [.. registrationByAthlete.Keys.Union(participationByAthlete.Keys)];

        Dictionary<int, AthleteRow> athletes = await dbContext.Set<Athlete>()
            .Where(a => athleteIds.Contains(a.AthleteId))
            .Select(a => new AthleteRow(a.AthleteId, a.Slug, a.Firstname + " " + a.Lastname, a.Gender))
            .ToDictionaryAsync(a => a.AthleteId, cancellationToken);

        return athleteIds.Select(id =>
        {
            AthleteRow athlete = athletes[id];
            ClassRow? registration = registrationByAthlete.GetValueOrDefault(id);
            ClassRow row = participationByAthlete.GetValueOrDefault(id) ?? registration!;
            int? lotNo = registration is not null ? registration.LotNo : row.LotNo;

            return new PreparationLifterRow(
                id,
                athlete.Slug,
                athlete.Name,
                new LifterClass(athlete.Gender, row.AgeCategorySlug ?? string.Empty, row.WeightCategoryId, row.WeightCategory, row.WeightCategoryMaxWeight),
                lotNo is > 0 ? lotNo : null,
                row.LiftingGroupId);
        }).ToList();
    }

    internal static async Task<GroupedLifters> ReadGroupedAsync(ResultsDbContext dbContext, int meetId, CancellationToken cancellationToken)
    {
        List<PreparationLifterRow> lifters = await ReadAsync(dbContext, meetId, cancellationToken);

        List<LiftingGroup> groups = await dbContext.Set<LiftingGroup>()
            .AsNoTracking()
            .Where(g => g.MeetId == meetId)
            .OrderBy(g => g.Number)
            .ToListAsync(cancellationToken);

        Dictionary<int, int> platformNumbers = await dbContext.Set<Platform>()
            .AsNoTracking()
            .Where(p => p.MeetId == meetId)
            .ToDictionaryAsync(p => p.PlatformId, p => p.Number, cancellationToken);

        HashSet<int> groupIds = [.. groups.Select(g => g.LiftingGroupId)];

        return new GroupedLifters(
            [.. groups.Select(g => new GroupedLifters.Group(g.LiftingGroupId, g.Number, g.LiftingSessionId, platformNumbers[g.PlatformId], InLotOrder(lifters.Where(l => l.LiftingGroupId == g.LiftingGroupId))))],
            InLotOrder(lifters.Where(l => l.LiftingGroupId is not int id || !groupIds.Contains(id))));
    }

    // How many of the same lifters each group has, by group id; a group without lifters is left out.
    internal static async Task<Dictionary<int, int>> CountByGroupAsync(ResultsDbContext dbContext, int meetId, CancellationToken cancellationToken)
    {
        IQueryable<int?> withParticipation = dbContext.Set<Participation>()
            .Where(p => p.MeetId == meetId)
            .Select(p => p.LiftingGroupId);

        List<int?> registeredOnly = await dbContext.ActiveNominations()
            .Where(n => n.MeetId == meetId && !dbContext.Set<Participation>().Any(p => p.MeetId == meetId && p.AthleteId == n.AthleteId))
            .Select(n => n.LiftingGroupId)
            .ToListAsync(cancellationToken);

        return registeredOnly
            .Concat(await withParticipation.ToListAsync(cancellationToken))
            .OfType<int>()
            .CountBy(id => id)
            .ToDictionary();
    }

    private static List<PreparationLifterRow> InLotOrder(IEnumerable<PreparationLifterRow> lifters) =>
        lifters
            .OrderBy(l => l.LotNo is null)
            .ThenBy(l => l.LotNo)
            .ThenBy(l => l.Name, IcelandicOrder)
            .ToList();

    private sealed record class ClassRow(
        int AthleteId,
        string? AgeCategorySlug,
        int WeightCategoryId,
        string WeightCategory,
        decimal WeightCategoryMaxWeight,
        int? LotNo,
        int? LiftingGroupId);

    private sealed record class AthleteRow(int AthleteId, string Slug, string Name, Gender Gender);
}
