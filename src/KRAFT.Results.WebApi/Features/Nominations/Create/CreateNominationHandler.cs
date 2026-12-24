using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.Create;

// Registers a lifter for a meet. It counts at once; KRAFT approves nothing (DOMAIN.md § Registration).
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
                Result<int> ageCategoryResult = await CheckAsync(access, meet, athlete, command, DateOnly.FromDateTime(now), cancellationToken);

                if (ageCategoryResult.IsFailure)
                {
                    return ageCategoryResult.Error;
                }

                Nomination nomination = Nomination.Register(
                    access.Caller,
                    meet.MeetId,
                    athlete.AthleteId,
                    ageCategoryResult.FromResult(),
                    command.WeightCategoryId,
                    now);

                dbContext.Set<Nomination>().Add(nomination);
                await dbContext.SaveChangesAsync(cancellationToken);
                nominationId = nomination.NominationId;

                return Result.Success();
            },
            cancellationToken);

        return result.IsFailure ? result.Error : new CreatedNomination(nominationId);
    }

    // The checks in the order DOMAIN.md § Registration gives; the first failure is the answer.
    private async Task<Result<int>> CheckAsync(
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

        if (check.Refusals.Count > 0)
        {
            return check.Refusals[0];
        }

        if (meet.WindowErrorOn(today) is Error windowError)
        {
            return windowError;
        }

        if (!check.EligibleAgeCategorySlugs.Contains(command.AgeCategorySlug))
        {
            return NominationErrors.AgeCategoryNotOffered;
        }

        int ageCategoryId = await dbContext.Set<AgeCategory>()
            .Where(c => c.Slug == command.AgeCategorySlug)
            .Select(c => c.AgeCategoryId)
            .FirstAsync(cancellationToken);

        bool weightCategoryOffered = await dbContext.ValidOn(meet.StartDate.ToDateTime(TimeOnly.MinValue), athlete.Gender)
            .Where(WeightCategoryQueries.OpenTo(command.AgeCategorySlug))
            .AnyAsync(w => w.WeightCategoryId == command.WeightCategoryId, cancellationToken);

        return weightCategoryOffered ? ageCategoryId : NominationErrors.WeightCategoryNotOffered;
    }

    private sealed record class AthleteRow(int AthleteId, Gender Gender);
}
