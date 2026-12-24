using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

// A participation stores a copy of the club its athlete's history gives on the meet date
// (docs/adr/0006-participation-stores-club-copy.md). Every path that changes a club history entry or a meet's
// start date sets it here, before its single SaveChangesAsync, so the copy changes in the same transaction.
internal sealed class ResultClubSync(ResultsDbContext dbContext)
{
    // Sets the club on the athlete's results whose club on the meet date differs between the two timelines,
    // and returns how many results get another club. Results outside that period are left alone.
    internal async Task<Result<int>> SyncAthleteAsync(int athleteId, ClubTimeline before, ClubTimeline after, CancellationToken cancellationToken)
    {
        List<(Participation Participation, DateOnly MeetDate)> results = (await dbContext.Set<Participation>()
            .Where(p => p.AthleteId == athleteId)
            .Select(p => new { Participation = p, p.Meet.StartDate })
            .ToListAsync(cancellationToken))
            .Select(x => (x.Participation, DateOnly.FromDateTime(x.StartDate)))
            .ToList();

        List<(Participation Participation, int? ClubId)> changes = [];

        foreach ((Participation participation, DateOnly meetDate) in results)
        {
            int? club = after.ClubIdOn(meetDate);

            if (club == before.ClubIdOn(meetDate) || club == participation.ClubId)
            {
                continue;
            }

            if (club is null)
            {
                return ClubHistoryErrors.ResultWouldLoseClub;
            }

            changes.Add((participation, club));
        }

        foreach ((Participation participation, int? club) in changes)
        {
            participation.SetClub(club);
        }

        return changes.Count;
    }

    // A new start date gives each result the club on that date; where the history gives none the stored club stays.
    internal async Task SyncMeetAsync(Meet meet, CancellationToken cancellationToken)
    {
        DateOnly meetDate = DateOnly.FromDateTime(meet.StartDate);

        List<Participation> participations = await dbContext.Set<Participation>()
            .Include(p => p.Athlete)
            .ThenInclude(a => a.ClubHistory)
            .Where(p => p.MeetId == meet.MeetId)
            .ToListAsync(cancellationToken);

        foreach (Participation participation in participations)
        {
            if (ClubTimeline.Of(participation.Athlete.ClubHistory).ClubIdOn(meetDate) is int club && club != participation.ClubId)
            {
                participation.SetClub(club);
            }
        }
    }
}
