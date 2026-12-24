using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Meets;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations;

// What approving and declining a request share: the request waits, the caller answers for the lifter's club on the
// meet date, and the last day to answer has not passed (DOMAIN.md § Registration).
internal static class NominationRequestAnswer
{
    internal static async Task<Result<AnsweredRequest>> FindAsync(
        ResultsDbContext dbContext,
        ClubAdminAccess access,
        string meetSlug,
        int nominationId,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        NominationMeetRow? meetRow = await dbContext.GetNominationMeetAsync(meetSlug, cancellationToken);

        if (meetRow is null)
        {
            return MeetErrors.MeetNotFound;
        }

        NominationMeet meet = meetRow.ToRules();

        Nomination? nomination = await dbContext.Set<Nomination>()
            .FirstOrDefaultAsync(n => n.NominationId == nominationId && n.MeetId == meet.MeetId, cancellationToken);

        if (nomination is null)
        {
            return NominationErrors.NotFound;
        }

        if (!nomination.IsUnansweredRequest)
        {
            return NominationErrors.RequestNotWaiting;
        }

        int? clubId = await dbContext.GetClubIdOnAsync(nomination.AthleteId, meet.StartDate, cancellationToken);

        if (!access.Covers(clubId))
        {
            return NominationErrors.AthleteNotInClub;
        }

        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        // A request not answered by the registration deadline has lapsed; nothing is written when it does.
        if (meet.IsAfterDeadlineOn(DateOnly.FromDateTime(now)))
        {
            return NominationErrors.RegistrationClosed;
        }

        return new AnsweredRequest(meet, nomination, now);
    }
}
