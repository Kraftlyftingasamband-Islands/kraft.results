using System.Globalization;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.GetMine;

// "Mínar skráningar" on the lifter's own athlete page (DOMAIN.md § Registration).
internal sealed class GetMyNominationsHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    private static readonly StringComparer IcelandicOrder = StringComparer.Create(new CultureInfo("is-IS"), ignoreCase: true);

    public async Task<Result<IReadOnlyList<MyRegistration>>> Handle(CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        int userId = callerResult.FromResult().UserId;

        NominationQueries.LinkedAthlete? athlete = await dbContext.GetLinkedAthleteAsync(userId, cancellationToken);

        if (athlete is null)
        {
            return NominationErrors.NoLinkedAthlete;
        }

        DateTime today = timeProvider.GetUtcNow().UtcDateTime.Date;
        int athleteId = athlete.AthleteId;

        // A meet has not ended through its last day: the end date, or the start date when the end date is unset
        // (DOMAIN.md § Ongoing meet).
        List<RegistrationRow> rows = await dbContext.Set<Nomination>()
            .Where(n => n.AthleteId == athleteId)
            .Where(MyRegistrationRules.IsShown)
            .Join(
                dbContext.Set<Meet>().Where(m => m.StartDate >= today || m.EndDate >= today),
                n => n.MeetId,
                m => m.MeetId,
                (n, m) => new { Nomination = n, Meet = m })
            .Join(dbContext.Set<AgeCategory>(), x => x.Nomination.AgeCategoryId, c => c.AgeCategoryId, (x, c) => new { x.Nomination, x.Meet, AgeCategory = c })
            .Join(
                dbContext.Set<WeightCategory>(),
                x => x.Nomination.WeightCategoryId,
                w => w.WeightCategoryId,
                (x, w) => new RegistrationRow(
                    new NominationMeetRow(
                        x.Meet.MeetId,
                        x.Meet.Slug,
                        x.Meet.Title,
                        x.Meet.StartDate,
                        x.Meet.EndDate,
                        x.Meet.IsChampionship,
                        x.Meet.IsInternational,
                        x.Meet.AgeGroups,
                        x.Meet.RegistrationOpensOn),
                    new NominationRegistrationRow(
                        x.Nomination.NominationId,
                        x.Nomination.AthleteId,
                        x.AgeCategory.Slug ?? string.Empty,
                        w.WeightCategoryId,
                        w.Title,
                        x.Nomination.RegisteredAfterDeadline,
                        x.Nomination.HasBoardExemption,
                        x.Nomination.ParticipationId != null),
                    x.Nomination.WithdrawnOn,
                    x.Nomination.RemovalReason,
                    x.Nomination.RequestedOn != null && x.Nomination.ApprovedOn == null,
                    x.Nomination.DeclinedOn != null,
                    x.Nomination.DeclineReason))
            .ToListAsync(cancellationToken);

        List<RegistrationRow> shown = rows
            .GroupBy(r => r.Meet.MeetId)
            .Select(g => g
                .OrderBy(r => r.Priority)
                .ThenByDescending(r => r.WithdrawnOn)
                .First())
            .OrderBy(r => r.Meet.StartDate)
            .ThenBy(r => r.Meet.Title, IcelandicOrder)
            .ToList();

        int[] athleteIds = [athleteId];
        List<MyRegistration> registrations = new(shown.Count);

        foreach (RegistrationRow row in shown)
        {
            Dictionary<int, NominationCandidate> candidates = await dbContext.GetCandidatesAsync(row.Meet.MeetId, athleteIds, cancellationToken);
            MyRegistration registration = ToRegistration(row, candidates[athleteId], athlete.Gender, DateOnly.FromDateTime(today));

            // The classes a waiting request may be changed to are those the lifter may ask for.
            if (registration.Status == MyRegistrationStatus.Waiting)
            {
                NominationMeet meet = row.Meet.ToRules();
                NominationClassOptions classOptions = await NominationClassOptions.LoadAsync(dbContext, meet.StartDate, cancellationToken);
                registration = registration with
                {
                    Options = classOptions.For(NominationRules.Check(meet, candidates[athleteId]).EligibleAgeCategorySlugs, athlete.Gender),
                };
            }

            registrations.Add(registration);
        }

        return registrations;
    }

    private static MyRegistration ToRegistration(RegistrationRow row, NominationCandidate candidate, Gender gender, DateOnly today)
    {
        NominationMeet meet = row.Meet.ToRules();

        // Only meets that have not ended are listed, so "Keppti ekki" never applies here.
        NominationMarks marks = row.Registration.Marks(meet, candidate, marksAbsentees: false);
        MyRegistrationStatus status = MyRegistrationRules.Status(row.WithdrawnOn, row.IsRequest, row.IsDeclined, row.RemovalReason, meet, today);

        return new MyRegistration(
            row.Meet.Slug,
            row.Meet.Title,
            DateOnly.FromDateTime(row.Meet.StartDate),
            row.Meet.AgeGroups,
            row.Registration.AgeCategorySlug.ToAgeCategoryLabel(gender.Value),
            row.Registration.WeightCategory,
            status,
            row.RemovalReason,
            status == MyRegistrationStatus.Registered ? marks.Ineligibility : [],
            marks.JoinedOn,
            marks.MemberRequiredFrom,
            row.Registration.NominationId,
            meet.Deadlines.RegistrationCloses,
            row.DeclineReason,
            row.Registration.AgeCategorySlug,
            row.Registration.WeightCategoryId,
            []);
    }

    // IsRequest holds for a request not approved.
    private sealed record class RegistrationRow(
        NominationMeetRow Meet,
        NominationRegistrationRow Registration,
        DateTime? WithdrawnOn,
        string? RemovalReason,
        bool IsRequest,
        bool IsDeclined,
        string? DeclineReason)
    {
        internal int Priority => MyRegistrationRules.Priority(WithdrawnOn, IsRequest, IsDeclined);
    }
}
