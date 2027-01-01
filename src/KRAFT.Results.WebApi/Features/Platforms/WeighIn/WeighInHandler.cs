using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.WeighIn;

// Weighs a lifter in with openers, all or nothing (DOMAIN.md § Weigh-in). A lifter without a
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
        Platform? platform = null;
        IReadOnlyList<Discipline> locked = [];
        IReadOnlyList<Discipline> lifted = [];

        if (participationId is not null)
        {
            platform = await FindPlatformAsync(participation, cancellationToken);
            (locked, lifted) = await LoadLockedOpenersAsync(meet, participation, cancellationToken);
        }

        // Compared before the openers sent replace the saved ones, and refused after a changed locked opener.
        bool isStale = command.Seen is WeighInSeen seen
            && Saved(participation, isSaved: participationId is not null, [.. contested.Except(locked)])
                .Refuses(seen, bodyWeightResult.FromResult(), openersResult.FromResult());

        Result requested = participation.RequestOpeners(openersResult.FromResult(), locked, user.Username);

        if (requested.IsFailure)
        {
            return requested;
        }

        if (isStale)
        {
            return WeighInErrors.Changed;
        }

        if (!command.Confirmed)
        {
            Result unquestioned = await OpenerWarnings.CheckAsync(
                dbContext,
                meet.Meet,
                athlete.Gender,
                participation.RequestedWeights.Where(r => r.Round == PlatformStart.OpeningRound).ToDictionary(r => r.Discipline, r => r.Weight),
                [.. locked, .. lifted],
                cancellationToken);

            if (unquestioned.IsFailure)
            {
                return unquestioned;
            }
        }

        if (platform is not null && ChangesASavedOpener())
        {
            // Writes the row under its row version. Its number stays the same, so EF Core must be told to write it.
            dbContext.Entry(platform).Property(p => p.Number).IsModified = true;
        }

        try
        {
            if (!await admission.SaveAsync(participation, registration, cancellationToken))
            {
                return MeetErrors.AthleteAlreadyRegistered;
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            return PreparationErrors.Changed;
        }
        catch (Exception ex) when (SerializableTransaction.IsDeadlock(ex))
        {
            return PreparationErrors.Changed;
        }

        logger.LogInformation("Weighed in athlete {AthleteSlug} at meet {MeetId} with participation {ParticipationId}", athleteSlug, meet.MeetId, participation.ParticipationId);
        return Result.Success();
    }

    private async Task<Result<Participation>> CorrectAsync(PreparationMeet meet, int participationId, BodyWeight bodyWeight, User user, CancellationToken cancellationToken)
    {
        Participation participation = (await rules.FindParticipationAsync(meet.MeetId, participationId, cancellationToken))!;
        AgeCategory ageCategory = participation.AgeCategory;
        Result changed = await rules.ChangeDetailsAsync(participation, bodyWeight, ageCategory, user.Username, cancellationToken);

        return changed.IsFailure ? changed.Error : participation;
    }

    private async Task<Platform?> FindPlatformAsync(Participation participation, CancellationToken cancellationToken) =>
        await dbContext.Set<Platform>()
            .FirstOrDefaultAsync(
                p => dbContext.Set<LiftingGroup>().Any(g => g.LiftingGroupId == participation.LiftingGroupId && g.PlatformId == p.PlatformId),
                cancellationToken);

    // Read after the platform: a press on the operator screen is then either seen here or changes the platform's row
    // version, which refuses this save.
    private async Task<(IReadOnlyList<Discipline> Locked, IReadOnlyList<Discipline> Lifted)> LoadLockedOpenersAsync(PreparationMeet meet, Participation participation, CancellationToken cancellationToken)
    {
        await dbContext.Entry(participation).Collection(p => p.RequestedWeights).LoadAsync(cancellationToken);
        PlatformStart start = await PlatformStart.LoadAsync(dbContext, meet, cancellationToken);
        List<Discipline> lifted = await dbContext.Set<Attempt>()
            .Where(a => a.ParticipationId == participation.ParticipationId && a.Round == PlatformStart.OpeningRound)
            .Select(a => a.Discipline)
            .ToListAsync(cancellationToken);

        IReadOnlyList<Discipline> locked = start.LockedOpeners(
            participation.LiftingGroupId,
            participation.RequestedWeights.Where(r => r.Round == PlatformStart.OpeningRound).Select(r => r.Discipline),
            lifted);

        return (locked, lifted);
    }

    // The body weight sent is already on the participation, so the saved one is the value it was read with.
    private StaleWeighIn Saved(Participation participation, bool isSaved, IReadOnlyCollection<Discipline> compared) => new(
        isSaved ? dbContext.Entry(participation).Property(p => p.Weight).OriginalValue.Value : null,
        participation.RequestedWeights.Where(r => r.Round == PlatformStart.OpeningRound).Select(r => new Opener(r.Discipline, r.Weight)),
        compared);

    private bool ChangesASavedOpener() =>
        dbContext.ChangeTracker.Entries<RequestedWeight>().Any(e => e.State is EntityState.Modified or EntityState.Deleted);
}
