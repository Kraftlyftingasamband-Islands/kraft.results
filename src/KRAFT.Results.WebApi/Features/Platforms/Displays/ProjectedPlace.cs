using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms.Live;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.Displays;

// The place a good lift at the weight would give the lifter in their ranking group (DOMAIN.md § Displays): only when
// places are calculated, the lifter is not banned and the lift would complete a total. The lifter's total is then made
// now; the others keep their stored totals. An extra attempt adds nothing to a total.
internal sealed class ProjectedPlace(ResultsDbContext dbContext)
{
    internal async Task<int?> IfGoodAsync(Meet meet, Participation lifter, Discipline discipline, short round, decimal weight, DateTime now, CancellationToken cancellationToken)
    {
        if (!meet.CalcPlaces)
        {
            return null;
        }

        IReadOnlyList<Discipline> lifts = meet.Category.GetDisciplines();
        decimal total = 0m;

        foreach (Discipline lift in lifts)
        {
            decimal best = lifter.Attempts
                .Where(a => a.Discipline == lift && a.Good && a.Round <= LiftingOrder.LastRound)
                .Select(a => a.Weight)
                .Append(lift == discipline && round <= LiftingOrder.LastRound ? weight : 0m)
                .Max();

            if (best == 0m)
            {
                return null;
            }

            total += best;
        }

        Athlete athlete = await dbContext.Set<Athlete>()
            .AsNoTracking()
            .Include(a => a.Bans)
            .SingleAsync(a => a.AthleteId == lifter.AthleteId, cancellationToken);

        if (athlete.HasActiveBan(DateOnly.FromDateTime(meet.StartDate)))
        {
            return null;
        }

        IQueryable<Participation> group = dbContext.Set<Participation>()
            .AsNoTracking()
            .Include(p => p.Attempts)
            .Where(p => p.MeetId == meet.MeetId
                && p.WeightCategoryId == lifter.WeightCategoryId
                && p.ParticipationId != lifter.ParticipationId
                && p.Total > 0
                && !p.Disqualified);

        if (meet.ResultModeId != (int)ResultMode.AgeCategoriesAndOpen)
        {
            group = group.Where(p => p.AgeCategoryId == lifter.AgeCategoryId);
        }

        List<Participation> rivals = await group.ToListAsync(cancellationToken);
        IEnumerable<Ranked> others = rivals.Select(p => new Ranked(p.ParticipationId, p.Total, p.Weight.Value, p.LotNo, p.TotalCompletedAt(lifts)));
        Ranked self = new(lifter.ParticipationId, total, lifter.Weight.Value, lifter.LotNo, now);

        List<Ranked> ranked = [.. others.Append(self).OrderByPlace(r => r.Total, r => r.BodyWeight, r => r.LotNo, r => r.CompletedAt)];

        return ranked.IndexOf(self) + 1;
    }

    private sealed record class Ranked(int ParticipationId, decimal Total, decimal BodyWeight, int LotNo, DateTime? CompletedAt);
}
