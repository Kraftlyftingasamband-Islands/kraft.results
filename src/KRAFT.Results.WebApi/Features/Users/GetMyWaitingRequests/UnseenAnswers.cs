using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Nominations.GetMine;
using KRAFT.Results.WebApi.Features.WeightCategories;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Users.GetMyWaitingRequests;

// The answers to the caller as an athlete that the caller has not seen (DOMAIN.md § Registration, "Svör til keppanda"):
// the state "Mínar skráningar" shows for each meet that has not ended, and the answer to the caller's latest claim.
// An answer is unseen when made after User.AnswersSeenOn by someone other than the caller; a lapse has no maker.
internal static class UnseenAnswers
{
    internal static async Task<IReadOnlyList<UnseenAnswer>> LoadAsync(
        ResultsDbContext dbContext,
        User caller,
        DateTime now,
        CancellationToken cancellationToken)
    {
        List<Answer> answers = [];
        NominationQueries.LinkedAthlete? athlete = await dbContext.GetLinkedAthleteAsync(caller.UserId, cancellationToken);

        if (athlete is not null)
        {
            answers.AddRange(await RegistrationAnswersAsync(dbContext, athlete, DateOnly.FromDateTime(now), cancellationToken));
        }

        if (await ClaimAnswerAsync(dbContext, caller.UserId, cancellationToken) is Answer claimAnswer)
        {
            answers.Add(claimAnswer);
        }

        return
        [
            .. answers
                .Where(a => a.On > caller.AnswersSeenOn && a.By != caller.Username)
                .OrderByDescending(a => a.On)
                .Select(a => a.Unseen),
        ];
    }

    private static async Task<Answer?> ClaimAnswerAsync(ResultsDbContext dbContext, int userId, CancellationToken cancellationToken)
    {
        ClaimRow? latest = await dbContext.Set<AthleteClaim>()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.RequestedOn)
            .ThenByDescending(c => c.AthleteClaimId)
            .Join(
                dbContext.Set<Athlete>(),
                c => c.AthleteId,
                a => a.AthleteId,
                (c, a) => new ClaimRow(c.Status, c.AnsweredOn, c.AnsweredBy, a.Slug, a.Firstname + " " + a.Lastname))
            .FirstOrDefaultAsync(cancellationToken);

        UnseenAnswerKind? kind = latest?.Status switch
        {
            AthleteClaimStatus.Approved => UnseenAnswerKind.ClaimApproved,
            AthleteClaimStatus.Rejected => UnseenAnswerKind.ClaimRejected,
            _ => null,
        };

        if (latest?.AnsweredOn is not DateTime answeredOn || kind is null)
        {
            return null;
        }

        return new Answer(
            answeredOn,
            latest.AnsweredBy,
            new UnseenAnswer(kind.Value, null, null, null, null, null, null, null, latest.Slug, latest.Name));
    }

    private static async Task<IEnumerable<Answer>> RegistrationAnswersAsync(
        ResultsDbContext dbContext,
        NominationQueries.LinkedAthlete athlete,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        DateTime todayStart = today.ToDateTime(TimeOnly.MinValue);
        int athleteId = athlete.AthleteId;

        // A meet has not ended through its last day (DOMAIN.md § Ongoing meet).
        List<RegistrationRow> rows = await dbContext.Set<Nomination>()
            .Where(n => n.AthleteId == athleteId)
            .Where(MyRegistrationRules.IsShown)
            .Join(
                dbContext.Set<Meet>().Where(m => m.StartDate >= todayStart || m.EndDate >= todayStart),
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
                    x.AgeCategory.Slug ?? string.Empty,
                    w.Title,
                    x.Nomination.RegisteredOn,
                    x.Nomination.RegisteredBy,
                    x.Nomination.ApprovedOn,
                    x.Nomination.ApprovedBy,
                    x.Nomination.RequestedOn != null && x.Nomination.ApprovedOn == null,
                    x.Nomination.DeclinedOn,
                    x.Nomination.DeclinedBy,
                    x.Nomination.DeclineReason,
                    x.Nomination.WithdrawnOn,
                    x.Nomination.WithdrawnBy,
                    x.Nomination.RemovalReason))
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.Meet.MeetId)
            .Select(g => g
                .OrderBy(r => MyRegistrationRules.Priority(r.WithdrawnOn, r.IsRequest, r.DeclinedOn is not null))
                .ThenByDescending(r => r.WithdrawnOn)
                .First())
            .Select(r => ToAnswer(r, athlete, today))
            .OfType<Answer>();
    }

    private static Answer? ToAnswer(RegistrationRow row, NominationQueries.LinkedAthlete athlete, DateOnly today)
    {
        NominationMeet meet = row.Meet.ToRules();
        MyRegistrationStatus status = MyRegistrationRules.Status(row.WithdrawnOn, row.IsRequest, row.DeclinedOn is not null, row.RemovalReason, meet, today);
        DateOnly closes = meet.Deadlines.RegistrationCloses;

        (UnseenAnswerKind Kind, DateTime On, string? By, string? Reason)? answer = status switch
        {
            MyRegistrationStatus.Registered => (UnseenAnswerKind.Registered, row.ApprovedOn ?? row.RegisteredOn, row.ApprovedBy ?? row.RegisteredBy, null),
            MyRegistrationStatus.Declined => (UnseenAnswerKind.Declined, row.DeclinedOn!.Value, row.DeclinedBy, row.DeclineReason),

            // A request lapses as the day after registration closes begins.
            MyRegistrationStatus.Lapsed => (UnseenAnswerKind.Lapsed, closes.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), null, null),
            MyRegistrationStatus.RemovedByKraft => (UnseenAnswerKind.RemovedByKraft, row.WithdrawnOn!.Value, row.WithdrawnBy, row.RemovalReason),
            MyRegistrationStatus.WithdrawnByClub => (UnseenAnswerKind.WithdrawnByClub, row.WithdrawnOn!.Value, row.WithdrawnBy, null),
            _ => null,
        };

        if (answer is not { } a)
        {
            return null;
        }

        return new Answer(
            a.On,
            a.By,
            new UnseenAnswer(
                a.Kind,
                row.Meet.Slug,
                row.Meet.Title,
                DateOnly.FromDateTime(row.Meet.StartDate),
                row.AgeCategorySlug.ToAgeCategoryLabel(athlete.Gender.Value),
                row.WeightCategory,
                a.Reason,
                a.Kind == UnseenAnswerKind.Lapsed ? closes : null,
                athlete.Slug,
                null));
    }

    private sealed record class ClaimRow(AthleteClaimStatus Status, DateTime? AnsweredOn, string? AnsweredBy, string Slug, string Name);

    // By is null for an answer nobody made, such as a lapse.
    private sealed record class Answer(DateTime On, string? By, UnseenAnswer Unseen);

    // IsRequest holds for a request not approved.
    private sealed record class RegistrationRow(
        NominationMeetRow Meet,
        string AgeCategorySlug,
        string WeightCategory,
        DateTime RegisteredOn,
        string RegisteredBy,
        DateTime? ApprovedOn,
        string? ApprovedBy,
        bool IsRequest,
        DateTime? DeclinedOn,
        string? DeclinedBy,
        string? DeclineReason,
        DateTime? WithdrawnOn,
        string? WithdrawnBy,
        string? RemovalReason);
}
