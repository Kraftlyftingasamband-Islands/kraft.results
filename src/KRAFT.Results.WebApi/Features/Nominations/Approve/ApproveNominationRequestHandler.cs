using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.Approve;

// The club approves a lifter's request, which turns the same record into the registration (DOMAIN.md § Registration).
internal sealed class ApproveNominationRequestHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result> Handle(string meetSlug, int nominationId, ApproveNominationRequestCommand command, CancellationToken cancellationToken)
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

        (NominationMeet meet, Nomination nomination, DateTime now) = requestResult.FromResult();

        Gender gender = await dbContext.Set<Athlete>()
            .Where(a => a.AthleteId == nomination.AthleteId)
            .Select(a => a.Gender)
            .FirstAsync(cancellationToken);

        Dictionary<int, NominationCandidate> candidates = await dbContext.GetCandidatesAsync(meet.MeetId, [nomination.AthleteId], cancellationToken);
        NominationCheck check = NominationRules.Check(meet, candidates[nomination.AthleteId]);
        IReadOnlyList<Error> refusals = access.IsGlobalAdmin ? check.RefusalsForGlobalAdmin(hasBoardExemption: false) : check.Refusals;

        if (refusals.Count > 0)
        {
            return refusals[0];
        }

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

        Result approved = nomination.Approve(access.Caller, ageCategoryResult.FromResult(), command.WeightCategoryId, now);

        if (approved.IsFailure)
        {
            return approved;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
