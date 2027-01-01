using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Features.WeightCategories;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace KRAFT.Results.WebApi.Features.Meets;

// The rules a lifter is weighed in at a meet by, shared by the results page and the weigh-in on the preparation page:
// the class body weight and age category give, the registered class, and the lot number and group.
internal sealed class ParticipantAdmission(ILogger<ParticipantAdmission> logger, ResultsDbContext dbContext, WeightCategoryResolver weightCategoryResolver)
{
    private readonly ILogger<ParticipantAdmission> _logger = logger;
    private readonly ResultsDbContext _dbContext = dbContext;
    private readonly WeightCategoryResolver _weightCategoryResolver = weightCategoryResolver;

    // Builds the participation and adds it to the context without saving. The athlete's club history must be loaded.
    internal async Task<Result<Participation>> AdmitAsync(
        Meet meet,
        Athlete athlete,
        Nomination? nomination,
        decimal bodyWeight,
        string? ageCategorySlug,
        User creator,
        CancellationToken cancellationToken)
    {
        DateOnly meetDate = DateOnly.FromDateTime(meet.StartDate);

        Result<AgeCategory> ageCategoryResult = await ResolveAgeCategoryAsync(meet, athlete, nomination, ageCategorySlug, cancellationToken);

        if (ageCategoryResult.IsFailure)
        {
            return ageCategoryResult.Error;
        }

        AgeCategory ageCategory = ageCategoryResult.FromResult();

        WeightCategory? weightCategory = await _weightCategoryResolver.ResolveAsync(
            meet.StartDate,
            athlete.Gender,
            ageCategory.Slug ?? string.Empty,
            bodyWeight,
            cancellationToken);

        if (weightCategory is null)
        {
            _logger.LogWarning("No matching weight category for body weight {BodyWeight}", bodyWeight);
            return MeetErrors.NoMatchingWeightCategory;
        }

        if (nomination is not null && !nomination.Admits(weightCategory))
        {
            _logger.LogWarning("Body weight {BodyWeight} is outside the registered weight class of nomination {NominationId}", bodyWeight, nomination.NominationId);
            return MeetErrors.OutsideRegisteredWeightClass;
        }

        Result<Participation> participationResult = Participation.Create(
            creator,
            athlete.AthleteId,
            meet.MeetId,
            weightCategory.WeightCategoryId,
            ageCategory.AgeCategoryId,
            bodyWeight,
            ClubTimeline.Of(athlete.ClubHistory).ClubIdOn(meetDate));

        if (participationResult.IsFailure)
        {
            return participationResult.Error;
        }

        Participation participation = participationResult.FromResult();

        // A registered lifter keeps the drawn number and the group; anyone else added after the draw gets the next number.
        if (nomination is null)
        {
            participation.AssignLot(await _dbContext.NextLotAsync(meet.MeetId, cancellationToken));
        }
        else
        {
            participation.AssignLot(nomination.Lot);
            participation.PlaceIn(nomination.LiftingGroupId);
        }

        _dbContext.Set<Participation>().Add(participation);

        return participation;
    }

    // Saves the participation with everything added to it, and attaches the registration, whose rack settings the
    // participation gets. False, with nothing saved, when another request added the lifter or weighed the
    // registration in first, or withdrew it. After that, nothing more may be saved on the context.
    internal async Task<bool> SaveAsync(Participation participation, Nomination? nomination, CancellationToken cancellationToken)
    {
        try
        {
            if (nomination is null)
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
                return true;
            }

            if (await SaveAndAttachAsync(participation, nomination.NominationId, cancellationToken))
            {
                return true;
            }
        }
        catch (DbUpdateException ex) when (ParticipationIndexes.IsAthleteTaken(ex))
        {
            _logger.LogWarning(ex, "Athlete {AthleteId} was added to meet {MeetId} by another request first", participation.AthleteId, participation.MeetId);
            return false;
        }

        _logger.LogWarning("Nomination {NominationId} was weighed in or withdrawn by another request", nomination.NominationId);
        return false;
    }

    // The participation, the link and the rack settings are saved together. The update lock waits for a concurrent weigh-in
    // of the same registration, or a change of its settings, to commit; what is then read is current until this commits.
    // The change of a rack setting takes the registration first too, so they wait for each other in the same order.
    private Task<bool> SaveAndAttachAsync(Participation participation, int nominationId, CancellationToken cancellationToken)
    {
        IExecutionStrategy strategy = _dbContext.Database.CreateExecutionStrategy();

        return strategy.ExecuteAsync(async () =>
        {
            await using IDbContextTransaction transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            Nomination? registration = await _dbContext.Set<Nomination>()
                .FromSql($"SELECT * FROM dbo.Nominations WITH (UPDLOCK) WHERE NominationId = {nominationId}")
                .SingleOrDefaultAsync(cancellationToken);

            if (registration is not { IsActive: true, HasParticipation: false })
            {
                await transaction.RollbackAsync(cancellationToken);

                if (registration is not null)
                {
                    _dbContext.Entry(registration).State = EntityState.Detached;
                }

                _dbContext.Entry(participation).State = EntityState.Detached;

                foreach (RequestedWeight requested in participation.RequestedWeights)
                {
                    _dbContext.Entry(requested).State = EntityState.Detached;
                }

                return false;
            }

            participation.ChangeRackSettings(registration.RackSettings, participation.CreatedBy);
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _dbContext.Set<Nomination>()
                .Where(n => n.NominationId == nominationId)
                .ExecuteUpdateAsync(n => n.SetProperty(x => x.ParticipationId, participation.ParticipationId), cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return true;
        });
    }

    // A given category is kept when it is the registration's or one the meet's age groups allow. Without one, the
    // registration's is used, or else the most specific allowed one (DOMAIN.md § Meet age groups).
    private async Task<Result<AgeCategory>> ResolveAgeCategoryAsync(
        Meet meet,
        Athlete athlete,
        Nomination? nomination,
        string? ageCategorySlug,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(ageCategorySlug) && nomination is not null)
        {
            return await _dbContext.Set<AgeCategory>()
                .FirstAsync(ac => ac.AgeCategoryId == nomination.AgeCategoryId, cancellationToken);
        }

        IReadOnlyList<string> allowedSlugs = AgeCategory.ResolveAllowedSlugs(
            athlete.DateOfBirth,
            DateOnly.FromDateTime(meet.StartDate),
            meet.AgeGroups);

        if (string.IsNullOrEmpty(ageCategorySlug))
        {
            if (allowedSlugs.Count == 0)
            {
                _logger.LogWarning("Athlete {AthleteId} has no age category that meet {MeetId} is for", athlete.AthleteId, meet.MeetId);
                return athlete.DateOfBirth is null ? MeetErrors.DateOfBirthMissing : MeetErrors.AgeGroupNotOffered;
            }

            ageCategorySlug = allowedSlugs[0];
        }

        AgeCategory? ageCategory = await _dbContext.Set<AgeCategory>()
            .FirstOrDefaultAsync(ac => ac.Slug == ageCategorySlug, cancellationToken);

        if (ageCategory is null)
        {
            return MeetErrors.AgeCategoryNotFound;
        }

        if (ageCategory.AgeCategoryId != nomination?.AgeCategoryId && !allowedSlugs.Contains(ageCategorySlug))
        {
            _logger.LogWarning("Athlete {AthleteId} may not enter age category {AgeCategorySlug} at meet {MeetId}", athlete.AthleteId, ageCategorySlug, meet.MeetId);
            return MeetErrors.AgeCategoryNotEligible;
        }

        return ageCategory;
    }
}
