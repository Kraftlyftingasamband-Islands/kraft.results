using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations;

internal static class NominationQueries
{
    internal static IQueryable<Nomination> ActiveNominations(this DbContext dbContext) =>
        dbContext.Set<Nomination>().Where(n => n.WithdrawnOn == null);

    // The meet's active registrations with their classes, for the given lifters or, without them, every lifter.
    internal static Task<List<NominationRegistrationRow>> GetRegistrationRowsAsync(
        this DbContext dbContext,
        int meetId,
        IReadOnlyCollection<int>? athleteIds,
        CancellationToken cancellationToken)
    {
        IQueryable<Nomination> nominations = dbContext.ActiveNominations().Where(n => n.MeetId == meetId);

        if (athleteIds is not null)
        {
            nominations = nominations.Where(n => athleteIds.Contains(n.AthleteId));
        }

        return nominations
            .Join(dbContext.Set<AgeCategory>(), n => n.AgeCategoryId, c => c.AgeCategoryId, (n, c) => new { Nomination = n, AgeCategory = c })
            .Join(
                dbContext.Set<WeightCategory>(),
                x => x.Nomination.WeightCategoryId,
                w => w.WeightCategoryId,
                (x, w) => new NominationRegistrationRow(
                    x.Nomination.NominationId,
                    x.Nomination.AthleteId,
                    x.AgeCategory.Slug ?? string.Empty,
                    w.WeightCategoryId,
                    w.Title,
                    x.Nomination.RegisteredAfterDeadline,
                    x.Nomination.HasBoardExemption,
                    x.Nomination.ParticipationId != null))
            .ToListAsync(cancellationToken);
    }

    // "Keppti ekki" shows once the meet's last day has passed and the meet has actual results (DOMAIN.md § Has actual
    // results), since results are often typed days after the meet.
    internal static async Task<bool> MarksAbsenteesAsync(this DbContext dbContext, NominationMeetRow meet, DateOnly today, CancellationToken cancellationToken) =>
        today > meet.LastDay
        && await dbContext.Set<Participation>().AnyAsync(p => p.MeetId == meet.MeetId && p.Attempts.Count > 0, cancellationToken);

    internal static Task<NominationMeetRow?> GetNominationMeetAsync(this DbContext dbContext, string slug, CancellationToken cancellationToken) =>
        dbContext.Set<Meet>()
            .Where(m => m.Slug == slug)
            .Select(m => new NominationMeetRow(
                m.MeetId,
                m.Slug,
                m.Title,
                m.StartDate,
                m.EndDate,
                m.IsChampionship,
                m.IsInternational,
                m.AgeGroups,
                m.RegistrationOpensOn))
            .FirstOrDefaultAsync(cancellationToken);

    // The club the lifter's history gives on the meet's start date (DOMAIN.md § Club history).
    internal static Task<int?> GetClubIdOnAsync(this DbContext dbContext, int athleteId, DateOnly day, CancellationToken cancellationToken) =>
        dbContext.Set<Athlete>()
            .Where(a => a.AthleteId == athleteId)
            .WithCurrentClub(day)
            .Select(a => a.Club == null ? (int?)null : a.Club.ClubId)
            .FirstOrDefaultAsync(cancellationToken);

    // The age category must be one the lifter is offered and the weight class one valid on the meet date for the
    // lifter's gender and that category. Answers the age category's id.
    internal static async Task<Result<int>> CheckClassChoiceAsync(
        this DbContext dbContext,
        NominationMeet meet,
        Gender gender,
        IReadOnlyList<string> eligibleAgeCategorySlugs,
        string ageCategorySlug,
        int weightCategoryId,
        CancellationToken cancellationToken)
    {
        if (!eligibleAgeCategorySlugs.Contains(ageCategorySlug))
        {
            return NominationErrors.AgeCategoryNotOffered;
        }

        int ageCategoryId = await dbContext.Set<AgeCategory>()
            .Where(c => c.Slug == ageCategorySlug)
            .Select(c => c.AgeCategoryId)
            .FirstAsync(cancellationToken);

        bool weightCategoryOffered = await dbContext.ValidOn(meet.StartDate.ToDateTime(TimeOnly.MinValue), gender)
            .Where(WeightCategoryQueries.OpenTo(ageCategorySlug))
            .AnyAsync(w => w.WeightCategoryId == weightCategoryId, cancellationToken);

        return weightCategoryOffered ? ageCategoryId : NominationErrors.WeightCategoryNotOffered;
    }

    internal static async Task<Dictionary<int, NominationCandidate>> GetCandidatesAsync(
        this DbContext dbContext,
        int meetId,
        IReadOnlyCollection<int> athleteIds,
        CancellationToken cancellationToken)
    {
        List<AthleteRow> athletes = await dbContext.Set<Athlete>()
            .Where(a => athleteIds.Contains(a.AthleteId))
            .Select(a => new AthleteRow(a.AthleteId, a.DateOfBirth, a.Kennitala != null))
            .ToListAsync(cancellationToken);

        List<HistoryRow> history = await dbContext.Set<ClubHistoryEntry>()
            .Where(e => athleteIds.Contains(e.AthleteId))
            .Select(e => new HistoryRow(e.AthleteId, e.StartDate, e.Club.Country == Country.Iceland))
            .ToListAsync(cancellationToken);

        List<BanRow> bans = await dbContext.Set<Ban>()
            .Where(b => athleteIds.Contains(b.AthleteId))
            .Select(b => new BanRow(b.AthleteId, b.FromDate, b.ToDate))
            .ToListAsync(cancellationToken);

        HashSet<int> withParticipation = (await dbContext.Set<Participation>()
            .Where(p => p.MeetId == meetId && athleteIds.Contains(p.AthleteId))
            .Select(p => p.AthleteId)
            .ToListAsync(cancellationToken)).ToHashSet();

        HashSet<int> withNomination = (await dbContext.ActiveNominations()
            .Where(n => n.MeetId == meetId && athleteIds.Contains(n.AthleteId))
            .Select(n => n.AthleteId)
            .ToListAsync(cancellationToken)).ToHashSet();

        return athletes.ToDictionary(
            a => a.AthleteId,
            a => new NominationCandidate(
                a.DateOfBirth,
                a.HasKennitala,
                [.. history.Where(h => h.AthleteId == a.AthleteId).Select(h => new NominationClubSpell(h.StartDate, h.IsIcelandic))],
                [.. bans.Where(b => b.AthleteId == a.AthleteId).Select(b => new NominationBan(DateOnly.FromDateTime(b.FromDate), DateOnly.FromDateTime(b.ToDate)))],
                withParticipation.Contains(a.AthleteId),
                withNomination.Contains(a.AthleteId)));
    }

    private sealed record class AthleteRow(int AthleteId, DateOnly? DateOfBirth, bool HasKennitala);

    private sealed record class HistoryRow(int AthleteId, DateOnly StartDate, bool IsIcelandic);

    private sealed record class BanRow(int AthleteId, DateTime FromDate, DateTime ToDate);
}
