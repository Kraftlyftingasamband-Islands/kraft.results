using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Athletes.SetKennitala;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.Request;

// A lifter asks their club to register them (DOMAIN.md § Registration, "Beiðni um skráningu").
internal sealed class RequestNominationHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    SetAthleteKennitalaHandler setKennitalaHandler,
    TimeProvider timeProvider)
{
    public async Task<Result<CreatedNomination>> Handle(string meetSlug, RequestNominationCommand command, CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        User caller = callerResult.FromResult();
        NominationQueries.LinkedAthlete? athlete = await dbContext.GetLinkedAthleteAsync(caller.UserId, cancellationToken);

        if (athlete is null)
        {
            return NominationErrors.NoLinkedAthlete;
        }

        NominationMeetRow? meetRow = await dbContext.GetNominationMeetAsync(meetSlug, cancellationToken);

        if (meetRow is null)
        {
            return MeetErrors.MeetNotFound;
        }

        NominationMeet meet = meetRow.ToRules();

        if (await dbContext.GetClubIdOnAsync(athlete.AthleteId, meet.StartDate, cancellationToken) is null)
        {
            return NominationErrors.NoClub;
        }

        // The kennitala is saved first, through the rules every kennitala follows, so it also fills a missing date of birth.
        if (!athlete.HasKennitala && !string.IsNullOrWhiteSpace(command.Kennitala))
        {
            Result<AthleteKennitala> kennitalaResult = await setKennitalaHandler.Handle(
                athlete.Slug,
                new SetAthleteKennitalaCommand(command.Kennitala),
                cancellationToken);

            if (kennitalaResult.IsFailure)
            {
                return kennitalaResult.Error;
            }

            dbContext.ChangeTracker.Clear();
        }

        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        DateOnly today = DateOnly.FromDateTime(now);
        int nominationId = 0;

        Result result = await SerializableTransaction.RunAsync(
            dbContext,
            NominationErrors.AlreadyRegistered,
            async () =>
            {
                await NominationWriteLock.AcquireAsync(dbContext, cancellationToken);
                Result<int> checkResult = await CheckAsync(meet, athlete, command, today, cancellationToken);

                if (checkResult.IsFailure)
                {
                    return checkResult.Error;
                }

                Nomination nomination = Nomination.Request(caller, meet.MeetId, athlete.AthleteId, checkResult.FromResult(), command.WeightCategoryId, now);
                dbContext.Set<Nomination>().Add(nomination);
                await dbContext.SaveChangesAsync(cancellationToken);
                nominationId = nomination.NominationId;

                return Result.Success();
            },
            cancellationToken);

        return result.IsFailure ? result.Error : new CreatedNomination(nominationId);
    }

    // The rules a club's registration follows, then the window without a global admin's extension, then the classes.
    // Answers the age category's id.
    private async Task<Result<int>> CheckAsync(
        NominationMeet meet,
        NominationQueries.LinkedAthlete athlete,
        RequestNominationCommand command,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        bool hasRequest = await dbContext.UnansweredRequests()
            .AnyAsync(n => n.MeetId == meet.MeetId && n.AthleteId == athlete.AthleteId, cancellationToken);

        if (hasRequest)
        {
            return NominationErrors.AlreadyRegistered;
        }

        Dictionary<int, NominationCandidate> candidates = await dbContext.GetCandidatesAsync(meet.MeetId, [athlete.AthleteId], cancellationToken);
        NominationCheck check = NominationRules.Check(meet, candidates[athlete.AthleteId]);

        if (check.Refusals.Count > 0)
        {
            return check.Refusals[0];
        }

        if (meet.WindowErrorOn(today) is Error windowError)
        {
            return windowError;
        }

        return await dbContext.CheckClassChoiceAsync(
            meet,
            athlete.Gender,
            check.EligibleAgeCategorySlugs,
            command.AgeCategorySlug,
            command.WeightCategoryId,
            cancellationToken);
    }
}
