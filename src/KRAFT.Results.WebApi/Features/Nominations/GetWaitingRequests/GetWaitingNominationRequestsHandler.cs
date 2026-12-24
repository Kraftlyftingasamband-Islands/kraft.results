using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.GetWaitingRequests;

// The requests to be registered that wait on KRAFT, on "Beiðnir": the lifter's club on the meet date has no active
// admin (DOMAIN.md § Club admin). Lapsed requests wait for nobody and are left out.
internal sealed class GetWaitingNominationRequestsHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<WaitingNominationRequest>> Handle(CancellationToken cancellationToken)
    {
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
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
                    x.Meet.Slug,
                    x.Meet.Title,
                    x.Meet.StartDate,
                    x.Athlete.Slug,
                    x.Athlete.Firstname + " " + x.Athlete.Lastname,
                    x.Athlete.Gender,
                    x.AgeCategory.Slug ?? string.Empty,
                    w.Title,
                    x.Nomination.RequestedOn!.Value))
            .ToListAsync(cancellationToken);

        List<WaitingNominationRequest> waiting = [];

        foreach (RequestRow request in requests.OrderBy(r => r.RequestedOn).ThenBy(r => r.NominationId))
        {
            DateOnly startDate = DateOnly.FromDateTime(request.MeetStartDate);
            ClubRow? club = await dbContext.Set<Athlete>()
                .Where(a => a.AthleteId == request.AthleteId)
                .WithCurrentClub(startDate)
                .Where(a => a.Club != null)
                .Select(a => new ClubRow(a.Club!.ClubId, a.Club.Title))
                .FirstOrDefaultAsync(cancellationToken);

            bool clubHasAdmin = club is not null
                && await dbContext.Set<ClubAdmin>().AnyAsync(a => a.EndedOn == null && a.ClubId == club.ClubId, cancellationToken);

            if (clubHasAdmin)
            {
                continue;
            }

            waiting.Add(new WaitingNominationRequest(
                request.NominationId,
                request.MeetSlug,
                request.MeetTitle,
                startDate,
                request.AthleteSlug,
                request.AthleteName,
                request.AgeCategorySlug.ToAgeCategoryLabel(request.Gender.Value),
                request.WeightCategory,
                club?.Title,
                RegistrationDeadlines.For(startDate).RegistrationCloses));
        }

        return waiting;
    }

    private sealed record class RequestRow(
        int NominationId,
        int AthleteId,
        string MeetSlug,
        string MeetTitle,
        DateTime MeetStartDate,
        string AthleteSlug,
        string AthleteName,
        Gender Gender,
        string AgeCategorySlug,
        string WeightCategory,
        DateTime RequestedOn);

    private sealed record class ClubRow(int ClubId, string Title);
}
