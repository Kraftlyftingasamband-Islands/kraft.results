using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Services;

namespace KRAFT.Results.WebApi.Features.Nominations.Decline;

// The club declines a lifter's request, with an optional reason the lifter sees (DOMAIN.md § Registration).
internal sealed class DeclineNominationRequestHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result> Handle(string meetSlug, int nominationId, DeclineNominationRequestCommand command, CancellationToken cancellationToken)
    {
        Result<ClubAdminAccess> accessResult = await ClubAdminAccess.ForCallerAsync(dbContext, httpContextService, cancellationToken);

        if (accessResult.IsFailure)
        {
            return accessResult.Error;
        }

        ClubAdminAccess access = accessResult.FromResult();
        Result<AnsweredRequest> requestResult = await NominationRequestAnswer.FindAsync(dbContext, access, meetSlug, nominationId, timeProvider, cancellationToken);

        if (requestResult.IsFailure)
        {
            return requestResult.Error;
        }

        (_, Nomination nomination, DateTime now) = requestResult.FromResult();
        Result declined = nomination.Decline(access.Caller, command.Reason, now);

        if (declined.IsFailure)
        {
            return declined;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
