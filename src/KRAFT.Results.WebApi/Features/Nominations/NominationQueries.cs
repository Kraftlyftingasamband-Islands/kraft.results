using System.Linq.Expressions;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations;

internal static class NominationQueries
{
    // A registration; the one predicate every count and list of registrations reads, so requests are in none.
    internal static readonly Expression<Func<Nomination, bool>> IsRegistration =
        n => n.WithdrawnOn == null && (n.RequestedOn == null || n.ApprovedOn != null);

    internal static readonly Expression<Func<Nomination, bool>> IsUnansweredRequest =
        n => n.WithdrawnOn == null && n.RequestedOn != null && n.ApprovedOn == null;

    internal static IQueryable<Nomination> ActiveNominations(this DbContext dbContext) =>
        dbContext.Set<Nomination>().Where(IsRegistration);

    // Requests nobody has answered or withdrawn, lapsed ones included (DOMAIN.md § Registration).
    internal static IQueryable<Nomination> UnansweredRequests(this DbContext dbContext) =>
        dbContext.Set<Nomination>().Where(IsUnansweredRequest);

    // The athlete linked to the user by an approved claim (DOMAIN.md § Club admin).
    internal static Task<LinkedAthlete?> GetLinkedAthleteAsync(this DbContext dbContext, int userId, CancellationToken cancellationToken) =>
        dbContext.Set<AthleteClaim>()
            .Where(c => c.UserId == userId && c.Status == AthleteClaimStatus.Approved)
            .Join(
                dbContext.Set<Athlete>(),
                c => c.AthleteId,
                a => a.AthleteId,
                (c, a) => new LinkedAthlete(a.AthleteId, a.Slug, a.Gender, a.Kennitala != null))
            .FirstOrDefaultAsync(cancellationToken);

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

    // The meet's unanswered requests with the classes asked for, for the given lifters or, without them, every lifter.
    internal static async Task<List<NominationRequestRow>> GetRequestRowsAsync(
        this DbContext dbContext,
        int meetId,
        IReadOnlyCollection<int>? athleteIds,
        CancellationToken cancellationToken)
    {
        IQueryable<Nomination> requests = dbContext.UnansweredRequests().Where(n => n.MeetId == meetId);

        if (athleteIds is not null)
        {
            requests = requests.Where(n => athleteIds.Contains(n.AthleteId));
        }

        List<NominationRequestRow> rows = await requests
            .Join(dbContext.Set<AgeCategory>(), n => n.AgeCategoryId, c => c.AgeCategoryId, (n, c) => new { Nomination = n, AgeCategory = c })
            .Join(
                dbContext.Set<WeightCategory>(),
                x => x.Nomination.WeightCategoryId,
                w => w.WeightCategoryId,
                (x, w) => new NominationRequestRow(
                    x.Nomination.NominationId,
                    x.Nomination.AthleteId,
                    x.Nomination.RequestedOn!.Value,
                    x.AgeCategory.Slug ?? string.Empty,
                    w.WeightCategoryId,
                    w.Title))
            .ToListAsync(cancellationToken);

        return [.. rows.OrderBy(r => r.RequestedOn).ThenBy(r => r.NominationId)];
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

    // The class of each lifter's latest recent result: one that counts as competing, not disqualified, in a meet that
    // started on or after 1 January of the previous year. Ties on the start date go to the latest result entered
    // (DOMAIN.md § Registration).
    internal static async Task<Dictionary<int, SuggestedWeightCategory>> GetSuggestedWeightCategoriesAsync(
        this DbContext dbContext,
        IReadOnlyCollection<int> athleteIds,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        DateTime todayStart = today.ToDateTime(TimeOnly.MinValue);
        DateTime recentFrom = RecentFrom(today).ToDateTime(TimeOnly.MinValue);

        List<SuggestionRow> rows = await dbContext.Set<Participation>()
            .Where(p => athleteIds.Contains(p.AthleteId))
            .Where(Competed.On(todayStart))
            .Where(p => !p.Disqualified && p.Meet.StartDate >= recentFrom)
            .Select(p => new SuggestionRow(p.AthleteId, p.ParticipationId, p.WeightCategoryId, p.Meet.StartDate))
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.AthleteId)
            .Select(g => g.OrderByDescending(r => r.MeetStartDate).ThenByDescending(r => r.ParticipationId).First())
            .ToDictionary(r => r.AthleteId, r => new SuggestedWeightCategory(r.WeightCategoryId, DateOnly.FromDateTime(r.MeetStartDate)));
    }

    // The lifters who are recent: they competed, for any club and disqualified or not, in a meet that started on or after
    // 1 January of the previous year, or the club-history entry that gives their club on the meet's start date started
    // then and is not estimated (DOMAIN.md § Registration).
    internal static async Task<HashSet<int>> GetRecentAthleteIdsAsync(
        this DbContext dbContext,
        IReadOnlyCollection<int> athleteIds,
        DateOnly meetStartDate,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        DateOnly recentFrom = RecentFrom(today);
        DateTime recentFromStart = recentFrom.ToDateTime(TimeOnly.MinValue);

        List<int> competed = await dbContext.Set<Participation>()
            .Where(p => athleteIds.Contains(p.AthleteId))
            .Where(Competed.On(today.ToDateTime(TimeOnly.MinValue)))
            .Where(p => p.Meet.StartDate >= recentFromStart)
            .Select(p => p.AthleteId)
            .Distinct()
            .ToListAsync(cancellationToken);

        List<EntryStartRow> entries = await dbContext.Set<ClubHistoryEntry>()
            .Where(e => athleteIds.Contains(e.AthleteId) && e.StartDate <= meetStartDate)
            .Select(e => new EntryStartRow(e.AthleteId, e.StartDate, e.IsEstimated))
            .ToListAsync(cancellationToken);

        IEnumerable<int> joined = entries
            .GroupBy(e => e.AthleteId)
            .Select(g => g.MaxBy(e => e.StartDate)!)
            .Where(e => e.StartDate >= recentFrom && !e.IsEstimated)
            .Select(e => e.AthleteId);

        return [.. competed, .. joined];
    }

    // The entries a club entered the start date of, per lifter (DOMAIN.md § Club history).
    internal static async Task<ILookup<int, ClubEnteredStartDate>> GetClubEnteredStartDatesAsync(
        this DbContext dbContext,
        IReadOnlyCollection<int> athleteIds,
        CancellationToken cancellationToken)
    {
        List<ClubEnteredRow> rows = await dbContext.Set<ClubHistoryEntry>()
            .Where(e => athleteIds.Contains(e.AthleteId) && e.EnteredByClubBy != null && e.EnteredByClubOn != null)
            .Select(e => new ClubEnteredRow(e.AthleteId, e.EnteredByClubBy!, e.EnteredByClubOn!.Value, e.StartDate, e.EnteredByClubPreviousStartDate))
            .ToListAsync(cancellationToken);

        return rows.ToLookup(r => r.AthleteId, r => new ClubEnteredStartDate(r.EnteredBy, r.EnteredOn, r.StartDate, r.PreviousStartDate));
    }

    // A club may correct the joining date of a lifter whose history is one entry, in that club (DOMAIN.md § Club history).
    internal static async Task<Dictionary<int, CorrectableClubHistoryEntry>> GetCorrectableEntriesAsync(
        this DbContext dbContext,
        int clubId,
        IReadOnlyCollection<int> athleteIds,
        CancellationToken cancellationToken)
    {
        List<CorrectableRow> rows = await dbContext.Set<ClubHistoryEntry>()
            .Where(e => athleteIds.Contains(e.AthleteId))
            .Select(e => new CorrectableRow(e.AthleteId, e.ClubHistoryEntryId, e.ClubId, e.StartDate))
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.AthleteId)
            .Where(g => g.Count() == 1 && g.Single().ClubId == clubId)
            .ToDictionary(g => g.Key, g => new CorrectableClubHistoryEntry(g.Single().ClubHistoryEntryId, clubId, g.Single().StartDate));
    }

    // Results and club entries from 1 January of the previous year on count as recent.
    private static DateOnly RecentFrom(DateOnly today) => new(today.Year - 1, 1, 1);

    internal sealed record class NominationRequestRow(
        int NominationId,
        int AthleteId,
        DateTime RequestedOn,
        string AgeCategorySlug,
        int WeightCategoryId,
        string WeightCategory);

    internal sealed record class SuggestedWeightCategory(int WeightCategoryId, DateOnly MeetOn);

    internal sealed record class LinkedAthlete(int AthleteId, string Slug, Gender Gender, bool HasKennitala);

    private sealed record class EntryStartRow(int AthleteId, DateOnly StartDate, bool IsEstimated);

    private sealed record class SuggestionRow(int AthleteId, int ParticipationId, int WeightCategoryId, DateTime MeetStartDate);

    private sealed record class ClubEnteredRow(int AthleteId, string EnteredBy, DateTime EnteredOn, DateOnly StartDate, DateOnly? PreviousStartDate);

    private sealed record class CorrectableRow(int AthleteId, int ClubHistoryEntryId, int ClubId, DateOnly StartDate);

    private sealed record class AthleteRow(int AthleteId, DateOnly? DateOfBirth, bool HasKennitala);

    private sealed record class HistoryRow(int AthleteId, DateOnly StartDate, bool IsIcelandic);

    private sealed record class BanRow(int AthleteId, DateTime FromDate, DateTime ToDate);
}
