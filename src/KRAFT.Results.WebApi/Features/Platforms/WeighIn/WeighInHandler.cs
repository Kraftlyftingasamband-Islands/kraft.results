using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.WeighIn;

// Weighs a lifter in with openers and rack settings, all or nothing (DOMAIN.md § Weigh-in). A lifter without a
// participation gets one by the results page's rules; a weighed lifter's body weight is corrected as on the results page.
internal sealed class WeighInHandler(
    ILogger<WeighInHandler> logger,
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider,
    ParticipantAdmission admission,
    ParticipationDetailsRules rules)
{
    public async Task<Result> Handle(string slug, string athleteSlug, WeighInCommand command, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();
        IReadOnlyList<Discipline> contested = meet.Meet.Category.GetDisciplines();

        Result<BodyWeight> bodyWeightResult = BodyWeight.Create(command.BodyWeight);

        if (bodyWeightResult.IsFailure)
        {
            return bodyWeightResult.Error;
        }

        Result<OpeningWeights> openersResult = OpeningWeights.Create(command.Openers ?? [], contested);

        if (openersResult.IsFailure)
        {
            return openersResult.Error;
        }

        // The form has no field for the lift-off, so the request's is dropped before the checks and the stored one is kept.
        RackSettings requested = (command.Settings ?? RackSettings.None) with { BenchLiftOff = RackSettings.None.BenchLiftOff };
        Result<LifterRackSettings> settingsResult = LifterRackSettings.Create(requested, contested);

        if (settingsResult.IsFailure)
        {
            return settingsResult.Error;
        }

        Result<User> userResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (userResult.IsFailure)
        {
            return userResult.Error;
        }

        Athlete? athlete = await dbContext.Set<Athlete>()
            .Include(a => a.ClubHistory)
            .FirstOrDefaultAsync(a => a.Slug == athleteSlug, cancellationToken);

        if (athlete is null)
        {
            return PreparationErrors.LifterNotFound;
        }

        User user = userResult.FromResult();
        int? participationId = await dbContext.Set<Participation>()
            .Where(p => p.MeetId == meet.MeetId && p.AthleteId == athlete.AthleteId)
            .Select(p => (int?)p.ParticipationId)
            .FirstOrDefaultAsync(cancellationToken);

        // Only a registered lifter gets a participation here; anyone else is added on the results page (DOMAIN.md § User).
        Nomination? registration = participationId is null
            ? await dbContext.ActiveNominations()
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.MeetId == meet.MeetId && n.AthleteId == athlete.AthleteId, cancellationToken)
            : null;

        if (participationId is null && registration is null)
        {
            return PreparationErrors.LifterNotFound;
        }

        Result<Participation> participationResult = participationId is int id
            ? await CorrectAsync(meet, id, bodyWeightResult.FromResult(), user, cancellationToken)
            : await admission.AdmitAsync(meet.Meet, athlete, registration, command.BodyWeight, ageCategorySlug: null, user, cancellationToken);

        if (participationResult.IsFailure)
        {
            return participationResult.Error;
        }

        Participation participation = participationResult.FromResult();
        LifterRackSettings settings = settingsResult.FromResult();

        if (participationId is not null)
        {
            PreparationEntities entities = await PreparationEntities.LoadAsync(dbContext, meet.MeetId, [athlete.AthleteId], cancellationToken);
            entities.ChangeRackSettings(athlete.AthleteId, settings with { BenchLiftOff = participation.BenchLiftOff }, user.Username);
        }

        participation.RequestOpeners(openersResult.FromResult(), user.Username);

        if (!await admission.SaveAsync(participation, registration, settings, cancellationToken))
        {
            return MeetErrors.AthleteAlreadyRegistered;
        }

        logger.LogInformation("Weighed in athlete {AthleteSlug} at meet {MeetId} with participation {ParticipationId}", athleteSlug, meet.MeetId, participation.ParticipationId);
        return Result.Success();
    }

    private async Task<Result<Participation>> CorrectAsync(PreparationMeet meet, int participationId, BodyWeight bodyWeight, User user, CancellationToken cancellationToken)
    {
        Participation participation = (await rules.FindParticipationAsync(meet.MeetId, participationId, cancellationToken))!;
        await dbContext.Entry(participation).Collection(p => p.RequestedWeights).LoadAsync(cancellationToken);

        AgeCategory ageCategory = participation.AgeCategory;
        Result changed = await rules.ChangeDetailsAsync(participation, bodyWeight, ageCategory, user.Username, cancellationToken);

        return changed.IsFailure ? changed.Error : participation;
    }
}
