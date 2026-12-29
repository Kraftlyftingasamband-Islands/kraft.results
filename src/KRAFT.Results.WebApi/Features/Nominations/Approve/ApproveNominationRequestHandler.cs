using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Platforms;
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

        // A change by the lifter at the same moment either is seen here or makes this approval lose, never both.
        return await SerializableTransaction.RunAsync(
            dbContext,
            NominationErrors.RequestChanged,
            () => ApproveAsync(access, meetSlug, nominationId, command, cancellationToken),
            cancellationToken);
    }

    private async Task<Result> ApproveAsync(
        ClubAdminAccess access,
        string meetSlug,
        int nominationId,
        ApproveNominationRequestCommand command,
        CancellationToken cancellationToken)
    {
        await NominationWriteLock.AcquireAsync(dbContext, cancellationToken);
        Result<AnsweredRequest> requestResult = await NominationRequestAnswer.FindAsync(dbContext, access, meetSlug, nominationId, timeProvider, cancellationToken);

        if (requestResult.IsFailure)
        {
            return requestResult.Error;
        }

        (NominationMeet meet, Nomination nomination, DateTime now) = requestResult.FromResult();

        // The club answers the classes it saw; a change back to them counts as no change.
        string? requestedAgeCategorySlug = await dbContext.Set<AgeCategory>()
            .Where(c => c.AgeCategoryId == nomination.AgeCategoryId)
            .Select(c => c.Slug)
            .FirstOrDefaultAsync(cancellationToken);

        if (requestedAgeCategorySlug != command.RequestedAgeCategorySlug || nomination.WeightCategoryId != command.RequestedWeightCategoryId)
        {
            return NominationErrors.RequestChanged;
        }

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

        nomination.AssignLot(await dbContext.NextLotAsync(meet.MeetId, cancellationToken));
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
