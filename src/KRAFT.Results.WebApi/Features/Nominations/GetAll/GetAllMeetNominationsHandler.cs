using System.Globalization;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.GetAll;

// The global admin's registration page: every club's registrations for a meet (DOMAIN.md § Registration).
// It is the second place a kennitala is read, after GET /athletes/{slug}/kennitala (DOMAIN.md § Kennitala).
internal sealed class GetAllMeetNominationsHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
{
    private static readonly StringComparer IcelandicOrder = StringComparer.Create(new CultureInfo("is-IS"), ignoreCase: true);

    public async Task<Result<AllMeetNominations>> Handle(string meetSlug, CancellationToken cancellationToken)
    {
        NominationMeetRow? meetRow = await dbContext.GetNominationMeetAsync(meetSlug, cancellationToken);

        if (meetRow is null)
        {
            return MeetErrors.MeetNotFound;
        }

        NominationMeet meet = meetRow.ToRules();
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        List<NominationRegistrationRow> registered = await dbContext.GetRegistrationRowsAsync(meet.MeetId, athleteIds: null, cancellationToken);

        // Requests lapse after the registration deadline and are then no longer shown to answer.
        List<NominationQueries.NominationRequestRow> requestRows = meet.IsAfterDeadlineOn(today)
            ? []
            : await dbContext.GetRequestRowsAsync(meet.MeetId, athleteIds: null, cancellationToken);
        List<int> athleteIds = [.. registered.Select(r => r.AthleteId).Concat(requestRows.Select(r => r.AthleteId)).Distinct()];

        List<LifterRow> lifters = await dbContext.Set<Athlete>()
            .Where(a => athleteIds.Contains(a.AthleteId))
            .WithCurrentClub(meet.StartDate)
            .Select(x => new LifterRow(
                x.Athlete.AthleteId,
                x.Athlete.Slug,
                x.Athlete.Firstname + " " + x.Athlete.Lastname,
                x.Athlete.DateOfBirth,
                x.Athlete.Gender,
                x.Athlete.Kennitala,
                x.Club == null ? null : x.Club.Title))
            .ToListAsync(cancellationToken);

        Dictionary<int, LifterRow> lifterById = lifters.ToDictionary(l => l.AthleteId);
        Dictionary<int, NominationCandidate> candidates = await dbContext.GetCandidatesAsync(meet.MeetId, athleteIds, cancellationToken);
        NominationClassOptions classOptions = await NominationClassOptions.LoadAsync(dbContext, meet.StartDate, cancellationToken);
        bool marksAbsentees = await dbContext.MarksAbsenteesAsync(meetRow, today, cancellationToken);
        ILookup<int, ClubEnteredStartDate> clubEntered = await dbContext.GetClubEnteredStartDatesAsync(athleteIds, cancellationToken);

        List<AdminRegisteredLifter> rows = registered
            .Select(r => (Row: r, Lifter: lifterById[r.AthleteId], Candidate: candidates[r.AthleteId]))
            .OrderBy(x => x.Lifter.Name, IcelandicOrder)
            .Select(x => new AdminRegisteredLifter(
                x.Row.NominationId,
                x.Lifter.Slug,
                x.Lifter.Name,
                x.Lifter.ClubTitle,
                x.Row.AgeCategorySlug,
                x.Row.AgeCategorySlug.ToAgeCategoryLabel(x.Lifter.Gender.Value),
                x.Row.WeightCategoryId,
                x.Row.WeightCategory,
                x.Lifter.Kennitala?.Formatted,
                !x.Row.HasParticipation,
                classOptions.For(NominationRules.OfferedAgeCategorySlugs(meet, x.Lifter.DateOfBirth), x.Lifter.Gender),
                x.Row.Marks(meet, x.Candidate, marksAbsentees),
                ClubEnteredJoiningDate(meet, x.Candidate, clubEntered[x.Row.AthleteId])))
            .ToList();

        List<NominationRequest> requests = requestRows
            .Select(r => (Row: r, Lifter: lifterById[r.AthleteId]))
            .Select(x => new NominationRequest(
                x.Row.NominationId,
                x.Lifter.Slug,
                x.Lifter.Name,
                x.Lifter.DateOfBirth?.Year,
                x.Lifter.ClubTitle,
                DateOnly.FromDateTime(x.Row.RequestedOn),
                x.Row.AgeCategorySlug,
                x.Row.AgeCategorySlug.ToAgeCategoryLabel(x.Lifter.Gender.Value),
                x.Row.WeightCategoryId,
                x.Row.WeightCategory,
                classOptions.For(NominationRules.OfferedAgeCategorySlugs(meet, x.Lifter.DateOfBirth), x.Lifter.Gender)))
            .ToList();

        return new AllMeetNominations(
            meetRow.Slug,
            meetRow.Title,
            meet.StartDate,
            meet.IsChampionship,
            meet.AgeGroups,
            meet.RegistrationOpensOn,
            meet.Deadlines,
            meet.WindowOn(today),
            meet.GlobalAdminWindowErrorOn(today) is null,
            rows,
            requests);
    }

    // The mark shows on the entry that gives the lifter's joining date for the meet.
    private static ClubEnteredStartDate? ClubEnteredJoiningDate(NominationMeet meet, NominationCandidate candidate, IEnumerable<ClubEnteredStartDate> entered)
    {
        DateOnly? joinedOn = NominationRules.JoinedIcelandicClubsOn(candidate.ClubHistory, meet.StartDate);
        return joinedOn is null ? null : entered.FirstOrDefault(e => e.StartDate == joinedOn);
    }

    private sealed record class LifterRow(
        int AthleteId,
        string Slug,
        string Name,
        DateOnly? DateOfBirth,
        Gender Gender,
        Kennitala? Kennitala,
        string? ClubTitle);
}
