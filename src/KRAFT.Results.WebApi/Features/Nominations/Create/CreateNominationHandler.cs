using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.Create;

// Registers a lifter for a meet. It counts at once; KRAFT approves nothing (DOMAIN.md § Registration). A lifter's
// unanswered request becomes the registration instead of a second record.
internal sealed class CreateNominationHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result<CreatedNomination>> Handle(string meetSlug, CreateNominationCommand command, CancellationToken cancellationToken)
    {
        Result<ClubAdminAccess> accessResult = await ClubAdminAccess.ForCallerAsync(dbContext, httpContextService, cancellationToken);

        if (accessResult.IsFailure)
        {
            return accessResult.Error;
        }

        ClubAdminAccess access = accessResult.FromResult();

        if (command.HasBoardExemption && !access.IsGlobalAdmin)
        {
            return ClubAdminErrors.Forbidden;
        }

        NominationMeetRow? meetRow = await dbContext.GetNominationMeetAsync(meetSlug, cancellationToken);

        if (meetRow is null)
        {
            return MeetErrors.MeetNotFound;
        }

        AthleteRow? athlete = await dbContext.Set<Athlete>()
            .Where(a => a.Slug == command.AthleteSlug)
            .Select(a => new AthleteRow(a.AthleteId, a.Gender))
            .FirstOrDefaultAsync(cancellationToken);

        if (athlete is null)
        {
            return AthleteErrors.AthleteNotFound;
        }

        NominationMeet meet = meetRow.ToRules();
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        int nominationId = 0;

        Result result = await SerializableTransaction.RunAsync(
            dbContext,
            NominationErrors.AlreadyRegistered,
            async () =>
            {
                await NominationWriteLock.AcquireAsync(dbContext, cancellationToken);
                DateOnly today = DateOnly.FromDateTime(now);
                Result<Registration> checkResult = await CheckAsync(access, meet, athlete, command, today, cancellationToken);

                if (checkResult.IsFailure)
                {
                    return checkResult.Error;
                }

                Registration registration = checkResult.FromResult();
                bool afterDeadline = meet.IsAfterDeadlineOn(today);

                // A waiting or lapsed request of the lifter becomes the registration, so nothing is typed twice.
                Nomination? nomination = await dbContext.UnansweredRequests()
                    .FirstOrDefaultAsync(n => n.MeetId == meet.MeetId && n.AthleteId == athlete.AthleteId, cancellationToken);

                if (nomination is null)
                {
                    nomination = Nomination.Register(
                        access.Caller,
                        meet.MeetId,
                        athlete.AthleteId,
                        registration.AgeCategoryId,
                        command.WeightCategoryId,
                        now,
                        registeredAfterDeadline: afterDeadline,
                        hasBoardExemption: registration.HasBoardExemption);

                    dbContext.Set<Nomination>().Add(nomination);
                }
                else
                {
                    Result approved = nomination.Approve(
                        access.Caller,
                        registration.AgeCategoryId,
                        command.WeightCategoryId,
                        now,
                        registeredAfterDeadline: afterDeadline,
                        hasBoardExemption: registration.HasBoardExemption);

                    if (approved.IsFailure)
                    {
                        return approved;
                    }
                }

                nomination.AssignLot(await dbContext.NextLotAsync(meet.MeetId, cancellationToken));
                await dbContext.SaveChangesAsync(cancellationToken);
                nominationId = nomination.NominationId;

                return Result.Success();
            },
            cancellationToken);

        return result.IsFailure ? result.Error : new CreatedNomination(nominationId);
    }

    // The checks in the order DOMAIN.md § Registration gives; the first failure is the answer. A global admin
    // registers through the meet's last day, without a kennitala, and past the rules the board's exemption covers.
    private async Task<Result<Registration>> CheckAsync(
        ClubAdminAccess access,
        NominationMeet meet,
        AthleteRow athlete,
        CreateNominationCommand command,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        int? clubId = await dbContext.GetClubIdOnAsync(athlete.AthleteId, meet.StartDate, cancellationToken);

        if (!access.Covers(clubId))
        {
            return NominationErrors.AthleteNotInClub;
        }

        Dictionary<int, NominationCandidate> candidates = await dbContext.GetCandidatesAsync(meet.MeetId, [athlete.AthleteId], cancellationToken);
        NominationCheck check = NominationRules.Check(meet, candidates[athlete.AthleteId]);

        IReadOnlyList<Error> refusals = access.IsGlobalAdmin
            ? check.RefusalsForGlobalAdmin(command.HasBoardExemption)
            : check.Refusals;

        if (refusals.Count > 0)
        {
            return refusals[0];
        }

        Error? windowError = access.IsGlobalAdmin ? meet.GlobalAdminWindowErrorOn(today) : meet.WindowErrorOn(today);

        if (windowError is not null)
        {
            return windowError;
        }

        Result<int> ageCategoryResult = await dbContext.CheckClassChoiceAsync(
            meet,
            athlete.Gender,
            check.EligibleAgeCategorySlugs,
            command.AgeCategorySlug,
            command.WeightCategoryId,
            cancellationToken);

        if (ageCategoryResult.IsFailure)
        {
            return ageCategoryResult.Error;
        }

        return new Registration(ageCategoryResult.FromResult(), command.HasBoardExemption && check.NeedsBoardExemption);
    }

    private sealed record class AthleteRow(int AthleteId, Gender Gender);

    private sealed record class Registration(int AgeCategoryId, bool HasBoardExemption);
}
