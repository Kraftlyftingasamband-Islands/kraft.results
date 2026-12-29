using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.Update;

// DOMAIN.md § Meet age groups: a lifter's category at a meet is their participation's, or without one their
// registration's. A weighed-in lifter corrected to another category counts in that one, since the registration
// cannot change once a participation is attached.
internal static class AgeGroupsInUse
{
    internal static async Task<IReadOnlyList<AgeGroupInUse>> FindAsync(
        DbContext dbContext,
        int meetId,
        MeetAgeGroups removed,
        CancellationToken cancellationToken)
    {
        if (removed == MeetAgeGroups.None)
        {
            return [];
        }

        IQueryable<Participation> participations = dbContext.Set<Participation>().Where(p => p.MeetId == meetId);

        List<LifterCategory> participating = await participations
            .Select(p => new LifterCategory(p.AthleteId, p.AgeCategory.Slug))
            .ToListAsync(cancellationToken);

        List<LifterCategory> registered = await dbContext.ActiveNominations()
            .Where(n => n.MeetId == meetId)
            .Where(n => !participations.Any(p => p.AthleteId == n.AthleteId))
            .Join(dbContext.Set<AgeCategory>(), n => n.AgeCategoryId, a => a.AgeCategoryId, (n, a) => new LifterCategory(n.AthleteId, a.Slug))
            .ToListAsync(cancellationToken);

        Dictionary<int, string?> categoryByAthlete = [];

        foreach (LifterCategory lifter in participating.Concat(registered))
        {
            categoryByAthlete.TryAdd(lifter.AthleteId, lifter.Slug);
        }

        return
        [
            .. removed.Each()
                .Select(group => new AgeGroupInUse(group, categoryByAthlete.Values.Count(slug => slug is not null && group.AgeCategorySlugs().Contains(slug))))
                .Where(g => g.AthleteCount > 0),
        ];
    }

    private sealed record class LifterCategory(int AthleteId, string? Slug);
}
