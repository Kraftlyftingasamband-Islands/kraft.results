using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace KRAFT.Results.WebApi.Features.Meets.AddParticipant;

internal sealed class AddParticipantHandler
{
    private readonly ILogger<AddParticipantHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly IHttpContextService _httpContextService;
    private readonly WeightCategoryResolver _weightCategoryResolver;
    private readonly TimeProvider _timeProvider;

    public AddParticipantHandler(ILogger<AddParticipantHandler> logger, ResultsDbContext dbContext, IHttpContextService httpContextService, WeightCategoryResolver weightCategoryResolver, TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        _weightCategoryResolver = weightCategoryResolver;
        _logger = logger;
        _dbContext = dbContext;
        _httpContextService = httpContextService;
    }

    public async Task<Result<int>> Handle(int meetId, AddParticipantCommand command, CancellationToken cancellationToken)
    {
        Result<User> creatorResult = await _dbContext.GetUserAsync(_httpContextService, cancellationToken);

        if (creatorResult.IsFailure)
        {
            return new Result<int>(creatorResult.Error);
        }

        User creator = creatorResult.FromResult();

        Meet? meet = await _dbContext.Set<Meet>()
            .Where(m => EF.Property<int>(m, "MeetId") == meetId)
            .FirstOrDefaultAsync(cancellationToken);

        if (meet is null)
        {
            _logger.LogWarning("Meet with Id {MeetId} was not found", meetId);
            return new Result<int>(MeetErrors.MeetNotFound);
        }

        Result<MeetOperatorAccess> accessResult = MeetOperatorAccess.ForMeet(_httpContextService, meet.Days, _timeProvider);

        if (accessResult.IsFailure)
        {
            return new Result<int>(accessResult.Error);
        }

        MeetOperatorAccess access = accessResult.FromResult();

        if (!access.IsAdmin && meet.IsInternational)
        {
            _logger.LogWarning("Meet operator {Username} attempted to add a participant to international meet {MeetId}", creator.Username, meetId);
            return new Result<int>(MeetOperatorErrors.Forbidden);
        }

        Athlete? athlete = await _dbContext.Set<Athlete>()
            .Include(a => a.ClubHistory)
            .FirstOrDefaultAsync(a => a.Slug == command.AthleteSlug, cancellationToken);

        if (athlete is null)
        {
            _logger.LogWarning("Athlete with slug {AthleteSlug} was not found", command.AthleteSlug);
            return new Result<int>(AthleteErrors.AthleteNotFound);
        }

        if (command.AgeCategorySlug is not null && command.AgeCategorySlug.Length > AgeCategory.SlugMaxLength)
        {
            return new Result<int>(MeetErrors.AgeCategorySlugTooLong);
        }

        bool alreadyRegistered = await _dbContext.Set<Participation>()
            .AnyAsync(p => p.MeetId == meetId && p.AthleteId == athlete.AthleteId, cancellationToken);

        if (alreadyRegistered)
        {
            _logger.LogWarning("Athlete {AthleteId} is already registered in meet {MeetId}", athlete.AthleteId, meetId);
            return new Result<int>(MeetErrors.AthleteAlreadyRegistered);
        }

        Nomination? nomination = await _dbContext.ActiveNominations()
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.MeetId == meetId && n.AthleteId == athlete.AthleteId, cancellationToken);

        // A meet operator weighs in registered lifters only; adding anyone else stays with admins (DOMAIN.md § User).
        if (!access.IsAdmin && nomination is null)
        {
            _logger.LogWarning("Meet operator {Username} attempted to add athlete {AthleteId} without an active registration to meet {MeetId}", creator.Username, athlete.AthleteId, meetId);
            return new Result<int>(MeetOperatorErrors.Forbidden);
        }

        DateOnly meetDate = DateOnly.FromDateTime(meet.StartDate);
        string ageSlug = AgeCategory.ResolveSlug(athlete.DateOfBirth, meetDate);

        if (!string.IsNullOrEmpty(command.AgeCategorySlug))
        {
            IReadOnlyList<string> eligibleSlugs = AgeCategory.ResolveEligibleSlugs(athlete.DateOfBirth, meetDate);
            if (eligibleSlugs.Contains(command.AgeCategorySlug))
            {
                ageSlug = command.AgeCategorySlug;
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
            command.BodyWeight,
            cancellationToken);

        if (weightCategory is null)
        {
            _logger.LogWarning("No matching weight category for body weight {BodyWeight}", command.BodyWeight);
            return new Result<int>(MeetErrors.NoMatchingWeightCategory);
        }

        if (nomination is not null && !nomination.Admits(weightCategory))
        {
            _logger.LogWarning("Body weight {BodyWeight} is outside the registered weight class of nomination {NominationId}", command.BodyWeight, nomination.NominationId);
            return new Result<int>(MeetErrors.OutsideRegisteredWeightClass);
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
            meetId,
            weightCategory.WeightCategoryId,
            ageCategory!.AgeCategoryId,
            command.BodyWeight,
            ClubTimeline.Of(athlete.ClubHistory).ClubIdOn(meetDate));

        if (participationResult.IsFailure)
        {
            return new Result<int>(participationResult.Error);
        }

        Participation participation = participationResult.FromResult();

        // A registered lifter keeps the drawn number and the group; anyone else added after the draw gets the next number.
        if (nomination is null)
        {
            participation.AssignLot(await _dbContext.NextLotAsync(meetId, cancellationToken));
        }
        else
        {
            participation.AssignLot(nomination.Lot);
            participation.PlaceIn(nomination.LiftingGroupId);
        }

        _dbContext.Set<Participation>().Add(participation);

        if (nomination is null)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        else if (!await SaveAndAttachAsync(participation, nomination.NominationId, cancellationToken))
        {
            _logger.LogWarning("Nomination {NominationId} was weighed in by another request", nomination.NominationId);
            return new Result<int>(MeetErrors.AthleteAlreadyRegistered);
        }

        _logger.LogInformation("Added athlete {AthleteSlug} to meet {MeetId} with participation {ParticipationId}", command.AthleteSlug, meetId, participation.ParticipationId);

        return participation.ParticipationId;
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
                return false;
            }

            await transaction.CommitAsync(cancellationToken);
            return true;
        });
    }
}
