using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.Withdraw;

// Withdrawing keeps the record, with who withdrew it and when (DOMAIN.md § Registration).
internal sealed class WithdrawNominationHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result> Handle(string meetSlug, int nominationId, CancellationToken cancellationToken)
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

        NominationMeet meet = meetRow.ToRules();

        Nomination? nomination = await dbContext.ActiveNominations()
            .FirstOrDefaultAsync(n => n.NominationId == nominationId && n.MeetId == meet.MeetId, cancellationToken);

        if (nomination is null)
        {
            return NominationErrors.NotFound;
        }

        int? clubId = await dbContext.GetClubIdOnAsync(nomination.AthleteId, meet.StartDate, cancellationToken);

        if (!access.Covers(clubId))
        {
            return NominationErrors.AthleteNotInClub;
        }

        if (nomination.HasParticipation)
        {
            return NominationErrors.HasParticipation;
        }

        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        if (meet.HasStartedOn(DateOnly.FromDateTime(now)))
        {
            return NominationErrors.MeetStarted;
        }

        nomination.Withdraw(access.Caller, now);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
