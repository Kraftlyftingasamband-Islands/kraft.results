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

        List<RegisteredRow> registered = await dbContext.ActiveNominations()
            .Where(n => n.MeetId == meet.MeetId && athleteIds.Contains(n.AthleteId))
            .Join(dbContext.Set<AgeCategory>(), n => n.AgeCategoryId, c => c.AgeCategoryId, (n, c) => new { Nomination = n, AgeCategory = c })
            .Join(
                dbContext.Set<WeightCategory>(),
                x => x.Nomination.WeightCategoryId,
                w => w.WeightCategoryId,
                (x, w) => new RegisteredRow(x.Nomination.NominationId, x.Nomination.AthleteId, x.AgeCategory.Slug ?? string.Empty, w.WeightCategoryId, w.Title))
            .ToListAsync(cancellationToken);

        Dictionary<int, NominationCandidate> candidates = await dbContext.GetCandidatesAsync(meet.MeetId, athleteIds, cancellationToken);
        Dictionary<string, List<WeightCategory>> weightCategories = await LoadWeightCategoriesAsync(meetRow.StartDate, cancellationToken);
        Dictionary<int, LifterRow> lifterById = lifters.ToDictionary(l => l.AthleteId);
        bool acceptsChanges = meet.AcceptsChangesOn(today);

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
                acceptsChanges && !candidates[x.Row.AthleteId].HasParticipation,
                AgeCategoryOptions(NominationRules.OfferedAgeCategorySlugs(meet, x.Lifter.DateOfBirth), x.Lifter.Gender, weightCategories)))
            .ToList();

        HashSet<int> registeredIds = [.. registered.Select(r => r.AthleteId)];

        List<ClubLifter> others = lifters
            .Where(l => !registeredIds.Contains(l.AthleteId))
            .Select(l => (Lifter: l, Check: NominationRules.Check(meet, candidates[l.AthleteId])))
            .OrderBy(x => x.Check.Status)
            .ThenBy(x => active.Contains(x.Lifter.AthleteId) ? 0 : 1)
            .ThenBy(x => x.Lifter.Name, IcelandicOrder)
            .Select(x => new ClubLifter(
                x.Lifter.Slug,
                x.Lifter.Name,
                BirthYear(x.Lifter.DateOfBirth),
                x.Check.Status,
                [.. x.Check.Refusals.Select(r => r.Code)],
                x.Check.JoinedOn,
                x.Check.MemberRequiredFrom,
                Options(x.Check, x.Lifter.Gender, weightCategories)))
            .ToList();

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
            others);
    }

    private static int? BirthYear(DateOnly? dateOfBirth) => dateOfBirth?.Year;

    // Only a lifter who can be registered is offered classes.
    private static List<NominationAgeCategoryOption> Options(
        NominationCheck check,
        Gender gender,
        Dictionary<string, List<WeightCategory>> weightCategories)
    {
        if (check.Status != ClubLifterStatus.Registrable)
        {
            return [];
        }

        return AgeCategoryOptions(check.EligibleAgeCategorySlugs, gender, weightCategories);
    }

    private static List<NominationAgeCategoryOption> AgeCategoryOptions(
        IReadOnlyList<string> ageCategorySlugs,
        Gender gender,
        Dictionary<string, List<WeightCategory>> weightCategories) =>
        ageCategorySlugs
            .Select(slug => new NominationAgeCategoryOption(slug, slug.ToAgeCategoryLabel(gender.Value), WeightOptions(slug, gender, weightCategories)))
            .ToList();

    private static List<NominationWeightCategoryOption> WeightOptions(
        string ageCategorySlug,
        Gender gender,
        Dictionary<string, List<WeightCategory>> weightCategories) =>
        weightCategories[gender.Value]
            .Where(WeightCategoryQueries.OpenTo(ageCategorySlug).Compile())
            .Select(w => new NominationWeightCategoryOption(w.WeightCategoryId, w.Title))
            .ToList();

    private async Task<Dictionary<string, List<WeightCategory>>> LoadWeightCategoriesAsync(DateTime meetStartDate, CancellationToken cancellationToken)
    {
        Dictionary<string, List<WeightCategory>> byGender = [];

        foreach (Gender gender in new[] { Gender.Male, Gender.Female })
        {
            byGender[gender.Value] = await dbContext.ValidOn(meetStartDate, gender)
                .AsNoTracking()
                .OrderBy(w => w.MaxWeight)
                .ToListAsync(cancellationToken);
        }

        return byGender;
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

    private sealed record class RegisteredRow(int NominationId, int AthleteId, string AgeCategorySlug, int WeightCategoryId, string WeightCategory);
}
