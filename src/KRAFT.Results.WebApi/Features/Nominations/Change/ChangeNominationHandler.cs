using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.Change;

// Moves a registered lifter to another age category or weight class (DOMAIN.md § Registration). Membership, ban,
// age and kennitala are not checked again: they were checked when the lifter was registered.
internal sealed class ChangeNominationHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result> Handle(string meetSlug, int nominationId, ChangeNominationCommand command, CancellationToken cancellationToken)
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

        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        // A global admin corrects classes with no date limit, since results are often typed days after the meet.
        if (!access.IsGlobalAdmin && !meet.AcceptsChangesOn(DateOnly.FromDateTime(now)))
        {
            return NominationErrors.WeightClassChangesClosed;
        }

        bool hasParticipation = await dbContext.Set<Participation>()
            .AnyAsync(p => p.MeetId == meet.MeetId && p.AthleteId == nomination.AthleteId, cancellationToken);

        if (hasParticipation)
        {
            return NominationErrors.HasParticipation;
        }

        AthleteRow athlete = await dbContext.Set<Athlete>()
            .Where(a => a.AthleteId == nomination.AthleteId)
            .Select(a => new AthleteRow(a.DateOfBirth, a.Gender))
            .FirstAsync(cancellationToken);

        Result<int> ageCategoryResult = await dbContext.CheckClassChoiceAsync(
            meet,
            athlete.Gender,
            NominationRules.OfferedAgeCategorySlugs(meet, athlete.DateOfBirth),
            command.AgeCategorySlug,
            command.WeightCategoryId,
            cancellationToken);

        if (ageCategoryResult.IsFailure)
        {
            return ageCategoryResult.Error;
        }

        nomination.Change(access.Caller, ageCategoryResult.FromResult(), command.WeightCategoryId, now);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    private sealed record class AthleteRow(DateOnly? DateOfBirth, Gender Gender);
}
