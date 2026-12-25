using System.Globalization;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.Get;

// The registration page of a club for a meet (DOMAIN.md § Registration).
internal sealed class GetMeetNominationsHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    private static readonly StringComparer IcelandicOrder = StringComparer.Create(new CultureInfo("is-IS"), ignoreCase: true);

    public async Task<Result<MeetNominations>> Handle(string meetSlug, string? clubSlug, CancellationToken cancellationToken)
    {
        Result<ClubAdminAccess> accessResult = await ClubAdminAccess.ForCallerAsync(dbContext, httpContextService, cancellationToken);

        if (accessResult.IsFailure)
        {
            return accessResult.Error;
        }

        ClubAdminAccess access = accessResult.FromResult();

        NominationMeetRow? meetRow = await dbContext.GetNominationMeetAsync(meetSlug, cancellationToken);

        if (meetRow is null)
        {
            return MeetErrors.MeetNotFound;
        }

        Club? club = await FindClubAsync(access, clubSlug, cancellationToken);

        if (club is null)
        {
            return ClubErrors.ClubNotFound;
        }

        if (!access.Covers(club.ClubId))
        {
            return ClubAdminErrors.Forbidden;
        }

        NominationMeet meet = meetRow.ToRules();
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        DateOnly today = DateOnly.FromDateTime(now);
        int clubId = club.ClubId;

        List<LifterRow> lifters = await dbContext.Set<Athlete>()
            .WithCurrentClub(meet.StartDate)
            .Where(x => x.Club != null && x.Club.ClubId == clubId)
            .Select(x => new LifterRow(
                x.Athlete.AthleteId,
                x.Athlete.Slug,
                x.Athlete.Firstname + " " + x.Athlete.Lastname,
                x.Athlete.DateOfBirth,
                x.Athlete.Gender))
            .ToListAsync(cancellationToken);

        List<int> athleteIds = [.. lifters.Select(l => l.AthleteId)];

        HashSet<int> active = (await dbContext.Set<Athlete>()
            .Where(a => athleteIds.Contains(a.AthleteId))
            .WithCurrentClub(today)
            .Where(ActiveAthleteRule.On(now))
            .Select(x => x.Athlete.AthleteId)
            .ToListAsync(cancellationToken)).ToHashSet();

        List<NominationRegistrationRow> registered = await dbContext.GetRegistrationRowsAsync(meet.MeetId, athleteIds, cancellationToken);

        Dictionary<int, NominationCandidate> candidates = await dbContext.GetCandidatesAsync(meet.MeetId, athleteIds, cancellationToken);
        NominationClassOptions classOptions = await NominationClassOptions.LoadAsync(dbContext, meet.StartDate, cancellationToken);
        Dictionary<int, LifterRow> lifterById = lifters.ToDictionary(l => l.AthleteId);
        bool acceptsChanges = meet.AcceptsChangesOn(today);
        bool marksAbsentees = await dbContext.MarksAbsenteesAsync(meetRow, today, cancellationToken);
        Dictionary<int, CorrectableClubHistoryEntry> correctable = await dbContext.GetCorrectableEntriesAsync(clubId, athleteIds, cancellationToken);
        Dictionary<int, NominationQueries.SuggestedWeightCategory> suggestions = await dbContext.GetSuggestedWeightCategoriesAsync(athleteIds, today, cancellationToken);

        List<RegisteredLifter> registeredLifters = registered
            .Select(r => (Row: r, Lifter: lifterById[r.AthleteId]))
            .OrderBy(x => x.Lifter.Name, IcelandicOrder)
            .Select(x => new RegisteredLifter(
                x.Row.NominationId,
                x.Lifter.Slug,
                x.Lifter.Name,
                BirthYear(x.Lifter.DateOfBirth),
                x.Row.AgeCategorySlug,
                x.Row.AgeCategorySlug.ToAgeCategoryLabel(x.Lifter.Gender.Value),
                x.Row.WeightCategoryId,
                x.Row.WeightCategory,
                acceptsChanges && !x.Row.HasParticipation,
                classOptions.For(NominationRules.OfferedAgeCategorySlugs(meet, x.Lifter.DateOfBirth), x.Lifter.Gender),
                x.Row.Marks(meet, candidates[x.Row.AthleteId], marksAbsentees)))
            .ToList();

        HashSet<int> registeredIds = [.. registered.Select(r => r.AthleteId)];

        // Requests lapse after the registration deadline and are then no longer shown to answer.
        List<NominationQueries.NominationRequestRow> requestRows = meet.IsAfterDeadlineOn(today)
            ? []
            : await dbContext.GetRequestRowsAsync(meet.MeetId, athleteIds, cancellationToken);
        HashSet<int> requestingIds = [.. requestRows.Select(r => r.AthleteId)];

        List<NominationRequest> requests = requestRows
            .Select(r => (Row: r, Lifter: lifterById[r.AthleteId]))
            .Select(x => new NominationRequest(
                x.Row.NominationId,
                x.Lifter.Slug,
                x.Lifter.Name,
                BirthYear(x.Lifter.DateOfBirth),
                club.Title,
                DateOnly.FromDateTime(x.Row.RequestedOn),
                x.Row.AgeCategorySlug,
                x.Row.AgeCategorySlug.ToAgeCategoryLabel(x.Lifter.Gender.Value),
                x.Row.WeightCategoryId,
                x.Row.WeightCategory,
                classOptions.For(NominationRules.OfferedAgeCategorySlugs(meet, x.Lifter.DateOfBirth), x.Lifter.Gender)))
            .ToList();

        List<ClubLifter> others = lifters
            .Where(l => !registeredIds.Contains(l.AthleteId) && !requestingIds.Contains(l.AthleteId))
            .Select(l => (Lifter: l, Check: NominationRules.Check(meet, candidates[l.AthleteId])))
            .OrderBy(x => x.Check.Status)
            .ThenBy(x => active.Contains(x.Lifter.AthleteId) ? 0 : 1)
            .ThenBy(x => x.Lifter.Name, IcelandicOrder)
            .Select(x => ToClubLifter(
                x.Lifter,
                x.Check,
                classOptions,
                x.Check.Refusals.Contains(NominationErrors.MembershipTooShort) ? correctable.GetValueOrDefault(x.Lifter.AthleteId) : null,
                suggestions.GetValueOrDefault(x.Lifter.AthleteId)))
            .ToList();

        List<RemovedLifter> removed = await RemovedAsync(meet.MeetId, athleteIds, registeredIds, lifterById, cancellationToken);

        return new MeetNominations(
            meetRow.Slug,
            meetRow.Title,
            meet.StartDate,
            meet.IsChampionship,
            meet.AgeGroups,
            meet.RegistrationOpensOn,
            meet.Deadlines,
            meet.WindowOn(today),
            !meet.HasStartedOn(today),
            club.Slug,
            club.Title,
            registeredLifters,
            others,
            removed,
            requests);
    }

    private static int? BirthYear(DateOnly? dateOfBirth) => dateOfBirth?.Year;

    private static ClubLifter ToClubLifter(
        LifterRow lifter,
        NominationCheck check,
        NominationClassOptions classOptions,
        CorrectableClubHistoryEntry? correctableEntry,
        NominationQueries.SuggestedWeightCategory? suggestion)
    {
        bool registrable = check.Status == ClubLifterStatus.Registrable;

        return new ClubLifter(
            lifter.Slug,
            lifter.Name,
            BirthYear(lifter.DateOfBirth),
            check.Status,
            [.. check.Refusals.Select(r => r.Code)],
            check.JoinedOn,
            check.MemberRequiredFrom,
            registrable ? classOptions.For(check.EligibleAgeCategorySlugs, lifter.Gender) : [],
            correctableEntry,
            registrable ? suggestion?.WeightCategoryId : null,
            registrable ? suggestion?.MeetOn : null);
    }

    // The club's registrations KRAFT removed, the latest per lifter, unless the lifter is registered again.
    private async Task<List<RemovedLifter>> RemovedAsync(
        int meetId,
        List<int> athleteIds,
        HashSet<int> registeredIds,
        Dictionary<int, LifterRow> lifterById,
        CancellationToken cancellationToken)
    {
        List<RemovedRow> rows = await dbContext.Set<Nomination>()
            .Where(n => n.MeetId == meetId && n.RemovalReason != null && athleteIds.Contains(n.AthleteId))
            .Join(dbContext.Set<AgeCategory>(), n => n.AgeCategoryId, c => c.AgeCategoryId, (n, c) => new { Nomination = n, AgeCategory = c })
            .Join(
                dbContext.Set<WeightCategory>(),
                x => x.Nomination.WeightCategoryId,
                w => w.WeightCategoryId,
                (x, w) => new RemovedRow(
                    x.Nomination.NominationId,
                    x.Nomination.AthleteId,
                    x.Nomination.WithdrawnOn!.Value,
                    x.AgeCategory.Slug ?? string.Empty,
                    w.Title,
                    x.Nomination.RemovalReason!))
            .ToListAsync(cancellationToken);

        return rows
            .Where(r => !registeredIds.Contains(r.AthleteId))
            .GroupBy(r => r.AthleteId)
            .Select(g => g.OrderByDescending(r => r.RemovedOn).First())
            .Select(r => (Row: r, Lifter: lifterById[r.AthleteId]))
            .OrderBy(x => x.Lifter.Name, IcelandicOrder)
            .Select(x => new RemovedLifter(
                x.Row.NominationId,
                x.Lifter.Name,
                x.Row.AgeCategorySlug.ToAgeCategoryLabel(x.Lifter.Gender.Value),
                x.Row.WeightCategory,
                x.Row.Reason))
            .ToList();
    }

    private Task<Club?> FindClubAsync(ClubAdminAccess access, string? clubSlug, CancellationToken cancellationToken)
    {
        IQueryable<Club> clubs = dbContext.Set<Club>().AsNoTracking();

        if (clubSlug is not null)
        {
            return clubs.FirstOrDefaultAsync(c => c.Slug == clubSlug, cancellationToken);
        }

        int? ownClubId = access.ClubId;
        return ownClubId is null
            ? Task.FromResult<Club?>(null)
            : clubs.FirstOrDefaultAsync(c => c.ClubId == ownClubId, cancellationToken);
    }

    private sealed record class LifterRow(int AthleteId, string Slug, string Name, DateOnly? DateOfBirth, Gender Gender);

    private sealed record class RemovedRow(int NominationId, int AthleteId, DateTime RemovedOn, string AgeCategorySlug, string WeightCategory, string Reason);
}
