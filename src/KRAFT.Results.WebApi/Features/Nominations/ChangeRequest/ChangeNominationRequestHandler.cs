using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.ChangeRequest;

// The lifter changes the classes of their own request until it is answered or has lapsed (DOMAIN.md § Registration).
// The other rules are not checked here: approval checks them again.
internal sealed class ChangeNominationRequestHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result> Handle(string meetSlug, int nominationId, ChangeNominationRequestCommand command, CancellationToken cancellationToken)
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

        // An approval at the same moment either sees the change or makes this request lose, never both.
        return await SerializableTransaction.RunAsync(
            dbContext,
            NominationErrors.RequestNotWaiting,
            () => ChangeAsync(caller, meet, nominationId, command, cancellationToken),
            cancellationToken);
    }

    private async Task<Result> ChangeAsync(
        User caller,
        NominationMeet meet,
        int nominationId,
        ChangeNominationRequestCommand command,
        CancellationToken cancellationToken)
    {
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

        Gender gender = await dbContext.Set<Athlete>()
            .Where(a => a.AthleteId == nomination.AthleteId)
            .Select(a => a.Gender)
            .FirstAsync(cancellationToken);

        Dictionary<int, NominationCandidate> candidates = await dbContext.GetCandidatesAsync(meet.MeetId, [nomination.AthleteId], cancellationToken);
        NominationCheck check = NominationRules.Check(meet, candidates[nomination.AthleteId]);

        Result<int> ageCategoryResult = await dbContext.CheckClassChoiceAsync(
            meet,
            gender,
            check.EligibleAgeCategorySlugs,
            command.AgeCategorySlug,
            command.WeightCategoryId,
            cancellationToken);

        if (ageCategoryResult.IsFailure)
        {
            return ageCategoryResult.Error;
        }

        Result changed = nomination.ChangeRequest(caller, ageCategoryResult.FromResult(), command.WeightCategoryId, now);

        if (changed.IsFailure)
        {
            return changed;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
