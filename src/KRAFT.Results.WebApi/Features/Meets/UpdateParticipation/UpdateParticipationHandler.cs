using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.UpdateParticipation;

internal sealed class UpdateParticipationHandler(
    ILogger<UpdateParticipationHandler> logger,
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    ParticipationDetailsRules rules)
{
    private readonly ILogger<UpdateParticipationHandler> _logger = logger;
    private readonly ResultsDbContext _dbContext = dbContext;
    private readonly IHttpContextService _httpContextService = httpContextService;
    private readonly ParticipationDetailsRules _rules = rules;

    public async Task<Result> Handle(
        int meetId,
        int participationId,
        UpdateParticipationCommand command,
        CancellationToken cancellationToken)
    {
        Participation? participation = await _rules.FindParticipationAsync(meetId, participationId, cancellationToken);

        if (participation is null)
        {
            _logger.LogWarning(
                "Participation {ParticipationId} not found for meet {MeetId}",
                participationId,
                meetId);
            return MeetErrors.ParticipationNotFound;
        }

        Result<User> userResult = await _dbContext.GetUserAsync(_httpContextService, cancellationToken);

        if (userResult.IsFailure)
        {
            return Result.Failure(userResult.Error);
        }

        Result<BodyWeight> bodyWeightResult = BodyWeight.Create(command.BodyWeight);

        if (bodyWeightResult.IsFailure)
        {
            return Result.Failure(bodyWeightResult.Error);
        }

        Result<AgeCategory> ageCategoryResult = await _rules.ResolveAgeCategoryAsync(
            participation,
            command.AgeCategorySlug,
            cancellationToken);

        if (ageCategoryResult.IsFailure)
        {
            return Result.Failure(ageCategoryResult.Error);
        }

        BodyWeight bodyWeight = bodyWeightResult.FromResult();
        AgeCategory ageCategory = ageCategoryResult.FromResult();

        Result<WeightCategory> weightCategoryResult = await _rules.ResolveWeightCategoryAsync(
            participation,
            bodyWeight,
            ageCategory,
            cancellationToken);

        if (weightCategoryResult.IsFailure)
        {
            _logger.LogWarning("No matching weight category for body weight {BodyWeight}", command.BodyWeight);
            return Result.Failure(weightCategoryResult.Error);
        }

        WeightCategory weightCategory = weightCategoryResult.FromResult();
        bool detailsChange = bodyWeight.Value != participation.Weight.Value || ageCategory.AgeCategoryId != participation.AgeCategoryId;

        if (detailsChange)
        {
            Nomination? nomination = await _dbContext.ActiveNominations()
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.ParticipationId == participationId, cancellationToken);

            if (nomination is not null && !nomination.Admits(weightCategory))
            {
                _logger.LogWarning("Body weight {BodyWeight} is outside the registered weight class of nomination {NominationId}", command.BodyWeight, nomination.NominationId);
                return MeetErrors.OutsideRegisteredWeightClass;
            }
        }

        participation.UpdateDetails(
            bodyWeight,
            ageCategory.AgeCategoryId,
            weightCategory.WeightCategoryId,
            userResult.FromResult().Username);

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Updated participation {ParticipationId} in meet {MeetId}",
            participationId,
            meetId);

        return Result.Success();
    }
}
