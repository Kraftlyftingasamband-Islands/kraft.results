using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.WithdrawRequest;

// The lifter withdraws their own request until it is answered or has lapsed (DOMAIN.md § Registration).
internal sealed class WithdrawNominationRequestHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result> Handle(string meetSlug, int nominationId, CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        User caller = callerResult.FromResult();
        NominationMeetRow? meetRow = await dbContext.GetNominationMeetAsync(meetSlug, cancellationToken);

        if (meetRow is null)
        {
            return MeetErrors.MeetNotFound;
        }

        NominationMeet meet = meetRow.ToRules();

        // Only the user who asked sees the request as theirs; anyone else is told it does not exist.
        Nomination? nomination = await dbContext.Set<Nomination>()
            .FirstOrDefaultAsync(
                n => n.NominationId == nominationId && n.MeetId == meet.MeetId && n.RequestedBy == caller.Username,
                cancellationToken);

        if (nomination is null)
        {
            return NominationErrors.NotFound;
        }

        if (!nomination.IsUnansweredRequest)
        {
            return NominationErrors.RequestNotWaiting;
        }

        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        if (meet.IsAfterDeadlineOn(DateOnly.FromDateTime(now)))
        {
            return NominationErrors.RegistrationClosed;
        }

        Result result = nomination.WithdrawRequest(caller, now);

        if (result.IsFailure)
        {
            return result;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
