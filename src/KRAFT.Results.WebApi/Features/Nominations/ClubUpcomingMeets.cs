using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Meets;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations;

// "Næstu mót" on "Mitt félag" (DOMAIN.md § Registration).
internal static class ClubUpcomingMeets
{
    // Every meet open for registration today, and every meet not yet started with a lifter registered for the
    // club, by start date. A lifter counts for the club their history gives on the meet date.
    internal static async Task<IReadOnlyList<ClubUpcomingMeet>> LoadAsync(DbContext dbContext, int clubId, DateOnly today, CancellationToken cancellationToken)
    {
        DateTime tomorrow = today.AddDays(1).ToDateTime(TimeOnly.MinValue);
        DateTime lastOpenStart = today.AddDays(RegistrationDeadlines.RegistrationClosesDaysBefore).ToDateTime(TimeOnly.MinValue);

        List<NominationMeetRow> meets = await dbContext.Set<Meet>()
            .Where(m => m.StartDate >= tomorrow)
            .Where(m => (!m.IsInternational && m.RegistrationOpensOn != null && m.RegistrationOpensOn <= today && m.StartDate >= lastOpenStart)
                || dbContext.Set<Nomination>().Any(n => n.MeetId == m.MeetId && n.WithdrawnOn == null))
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
            .ToListAsync(cancellationToken);

        List<ClubUpcomingMeet> rows = [];

        foreach (NominationMeetRow row in meets.OrderBy(m => m.StartDate).ThenBy(m => m.Title, StringComparer.Ordinal))
        {
            NominationMeet meet = row.ToRules();
            NominationWindow window = meet.WindowOn(today);
            int registered = await CountRegisteredAsync(dbContext, clubId, meet, cancellationToken);

            if (window != NominationWindow.Open && registered == 0)
            {
                continue;
            }

            rows.Add(new ClubUpcomingMeet(
                row.Slug,
                row.Title,
                meet.StartDate,
                window,
                meet.Deadlines,
                registered,
                meet.AcceptsChangesOn(today)));
        }

        return rows;
    }

    // The domestic meet whose registration opens soonest after today.
    internal static Task<NextRegistrationOpening?> NextOpeningAsync(DbContext dbContext, DateOnly today, CancellationToken cancellationToken) =>
        dbContext.Set<Meet>()
            .Where(m => !m.IsInternational && m.RegistrationOpensOn != null && m.RegistrationOpensOn > today)
            .OrderBy(m => m.RegistrationOpensOn)
            .ThenBy(m => m.StartDate)
            .ThenBy(m => m.Title)
            .Select(m => new NextRegistrationOpening(m.Title, m.RegistrationOpensOn!.Value))
            .FirstOrDefaultAsync(cancellationToken);

    private static Task<int> CountRegisteredAsync(DbContext dbContext, int clubId, NominationMeet meet, CancellationToken cancellationToken)
    {
        IQueryable<int> inClub = dbContext.Set<Athlete>()
            .WithCurrentClub(meet.StartDate)
            .Where(x => x.Club != null && x.Club.ClubId == clubId)
            .Select(x => x.Athlete.AthleteId);

        return dbContext.ActiveNominations()
            .CountAsync(n => n.MeetId == meet.MeetId && inClub.Contains(n.AthleteId), cancellationToken);
    }
}
