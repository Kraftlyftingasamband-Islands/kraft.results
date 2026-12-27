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
        string ageSlug = AgeCategory.ResolveSlug(athlete.DateOfBirth, meetDate);

        if (!string.IsNullOrEmpty(ageCategorySlug))
        {
            IReadOnlyList<string> eligibleSlugs = AgeCategory.ResolveEligibleSlugs(athlete.DateOfBirth, meetDate);
            if (eligibleSlugs.Contains(ageCategorySlug))
            {
                ageSlug = ageCategorySlug;
            }
        }
        else if (nomination is not null)
        {
            ageSlug = await _dbContext.Set<AgeCategory>()
                .Where(ac => ac.AgeCategoryId == nomination.AgeCategoryId)
                .Select(ac => ac.Slug ?? ageSlug)
                .FirstAsync(cancellationToken);
        }

        WeightCategory? weightCategory = await _weightCategoryResolver.ResolveAsync(
            meet.StartDate,
            athlete.Gender,
            ageSlug,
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

        AgeCategory? ageCategory = await _dbContext.Set<AgeCategory>()
            .FirstOrDefaultAsync(ac => ac.Slug == ageSlug, cancellationToken);

        if (ageCategory is null)
        {
            ageCategory = await _dbContext.Set<AgeCategory>()
                .FirstOrDefaultAsync(ac => ac.Slug == "open", cancellationToken);
        }

        Result<Participation> participationResult = Participation.Create(
            creator,
            athlete.AthleteId,
            meet.MeetId,
            weightCategory.WeightCategoryId,
            ageCategory!.AgeCategoryId,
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

    // Saves the participation with everything added to it, and attaches the registration. False, with nothing saved,
    // when another request weighed the registration in first.
    internal async Task<bool> SaveAsync(Participation participation, Nomination? nomination, CancellationToken cancellationToken)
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

        _logger.LogWarning("Nomination {NominationId} was weighed in by another request", nomination.NominationId);
        return false;
    }

    // The participation and the link are saved together. The conditional update waits for a concurrent weigh-in of the
    // same registration to commit and then changes no row, so the second admin's participation is rolled back.
    private Task<bool> SaveAndAttachAsync(Participation participation, int nominationId, CancellationToken cancellationToken)
    {
        IExecutionStrategy strategy = _dbContext.Database.CreateExecutionStrategy();

        return strategy.ExecuteAsync(async () =>
        {
            await using IDbContextTransaction transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            await _dbContext.SaveChangesAsync(cancellationToken);

            int attached = await _dbContext.Set<Nomination>()
                .Where(NominationQueries.IsRegistration)
                .Where(n => n.NominationId == nominationId && n.ParticipationId == null)
                .ExecuteUpdateAsync(n => n.SetProperty(x => x.ParticipationId, participation.ParticipationId), cancellationToken);

            if (attached == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                _dbContext.Entry(participation).State = EntityState.Detached;

                foreach (RequestedWeight requested in participation.RequestedWeights)
                {
                    _dbContext.Entry(requested).State = EntityState.Detached;
                }

                return false;
            }

            await transaction.CommitAsync(cancellationToken);
            return true;
        });
    }
}
