using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.GetWaitingRequests;

// The requests to be registered answered outside the meet page, on "Mitt félag" and "Beiðnir"
// (DOMAIN.md § Registration). Lapsed requests wait for nobody and are left out.
internal static class WaitingNominationRequests
{
    // Each request with the lifter's club on the meet date, earliest answer deadline first, then oldest first.
    internal static async Task<IReadOnlyList<WaitingNominationRequestRow>> LoadAsync(DbContext dbContext, DateOnly today, CancellationToken cancellationToken)
    {
        DateTime lastOpenStart = today.AddDays(RegistrationDeadlines.RegistrationClosesDaysBefore).ToDateTime(TimeOnly.MinValue);

        List<RequestRow> requests = await dbContext.UnansweredRequests()
            .Join(dbContext.Set<Meet>().Where(m => m.StartDate >= lastOpenStart), n => n.MeetId, m => m.MeetId, (n, m) => new { Nomination = n, Meet = m })
            .Join(dbContext.Set<Athlete>(), x => x.Nomination.AthleteId, a => a.AthleteId, (x, a) => new { x.Nomination, x.Meet, Athlete = a })
            .Join(dbContext.Set<AgeCategory>(), x => x.Nomination.AgeCategoryId, c => c.AgeCategoryId, (x, c) => new { x.Nomination, x.Meet, x.Athlete, AgeCategory = c })
            .Join(
                dbContext.Set<WeightCategory>(),
                x => x.Nomination.WeightCategoryId,
                w => w.WeightCategoryId,
                (x, w) => new RequestRow(
                    x.Nomination.NominationId,
                    x.Nomination.AthleteId,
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
                    x.Athlete.Slug,
                    x.Athlete.Firstname + " " + x.Athlete.Lastname,
                    x.Athlete.DateOfBirth,
                    x.Athlete.Gender,
                    x.AgeCategory.Slug ?? string.Empty,
                    w.WeightCategoryId,
                    w.Title,
                    x.Nomination.RequestedOn!.Value))
            .ToListAsync(cancellationToken);

        Dictionary<DateOnly, NominationClassOptions> classOptionsByDate = [];
        List<WaitingNominationRequestRow> waiting = [];

        foreach (RequestRow request in requests
            .OrderBy(r => RegistrationDeadlines.For(DateOnly.FromDateTime(r.Meet.StartDate)).RegistrationCloses)
            .ThenBy(r => r.RequestedOn)
            .ThenBy(r => r.NominationId))
        {
            NominationMeet meet = request.Meet.ToRules();
            ClubRow? club = await dbContext.Set<Athlete>()
                .Where(a => a.AthleteId == request.AthleteId)
                .WithCurrentClub(meet.StartDate)
                .Where(a => a.Club != null)
                .Select(a => new ClubRow(a.Club!.ClubId, a.Club.Title))
                .FirstOrDefaultAsync(cancellationToken);

            if (!classOptionsByDate.TryGetValue(meet.StartDate, out NominationClassOptions? classOptions))
            {
                classOptions = await NominationClassOptions.LoadAsync(dbContext, meet.StartDate, cancellationToken);
                classOptionsByDate[meet.StartDate] = classOptions;
            }

            waiting.Add(new WaitingNominationRequestRow(
                club?.ClubId,
                meet.WindowOn(today) == NominationWindow.Open,
                new WaitingNominationRequest(
                    request.NominationId,
                    request.Meet.Slug,
                    request.Meet.Title,
                    meet.StartDate,
                    request.AthleteSlug,
                    request.AthleteName,
                    request.AgeCategorySlug.ToAgeCategoryLabel(request.Gender.Value),
                    request.WeightCategory,
                    club?.Title,
                    meet.Deadlines.RegistrationCloses,
                    request.DateOfBirth?.Year,
                    request.AgeCategorySlug,
                    request.WeightCategoryId,
                    classOptions.For(NominationRules.OfferedAgeCategorySlugs(meet, request.DateOfBirth), request.Gender))));
        }

        return waiting;
    }

    private sealed record class RequestRow(
        int NominationId,
        int AthleteId,
        NominationMeetRow Meet,
        string AthleteSlug,
        string AthleteName,
        DateOnly? DateOfBirth,
        Gender Gender,
        string AgeCategorySlug,
        int WeightCategoryId,
        string WeightCategory,
        DateTime RequestedOn);

    private sealed record class ClubRow(int ClubId, string Title);
}
