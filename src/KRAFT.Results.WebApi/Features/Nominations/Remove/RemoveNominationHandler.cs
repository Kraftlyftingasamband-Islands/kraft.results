using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.Remove;

// "Fjarlægja": KRAFT takes a registration off with a reason, at any date (DOMAIN.md § Registration).
internal sealed class RemoveNominationHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result> Handle(string meetSlug, int nominationId, RemoveNominationCommand command, CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        NominationMeetRow? meetRow = await dbContext.GetNominationMeetAsync(meetSlug, cancellationToken);

        if (meetRow is null)
        {
            return MeetErrors.MeetNotFound;
        }

        Nomination? nomination = await dbContext.ActiveNominations()
            .FirstOrDefaultAsync(n => n.NominationId == nominationId && n.MeetId == meetRow.MeetId, cancellationToken);

        if (nomination is null)
        {
            return NominationErrors.NotFound;
        }

        bool hasParticipation = await dbContext.Set<Participation>()
            .AnyAsync(p => p.MeetId == meetRow.MeetId && p.AthleteId == nomination.AthleteId, cancellationToken);

        if (hasParticipation)
        {
            return NominationErrors.HasParticipation;
        }

        Result removed = nomination.Remove(callerResult.FromResult(), command.Reason, timeProvider.GetUtcNow().UtcDateTime);

        if (removed.IsFailure)
        {
            return removed.Error;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
