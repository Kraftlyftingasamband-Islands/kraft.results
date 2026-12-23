using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Clubs;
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

        Result clubResult = await ValidateClubAsync(participation, command.ClubId, cancellationToken);

        if (clubResult.IsFailure)
        {
            return clubResult;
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

        participation.UpdateDetails(
            bodyWeight,
            ageCategory.AgeCategoryId,
            weightCategoryResult.FromResult().WeightCategoryId,
            participation.Meet.IsInternational ? participation.ClubId : command.ClubId,
            userResult.FromResult().Username);

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Updated participation {ParticipationId} in meet {MeetId}",
            participationId,
            meetId);

        return Result.Success();
    }

    private async Task<Result> ValidateClubAsync(Participation participation, int? clubId, CancellationToken cancellationToken)
    {
        if (clubId is null || clubId == participation.ClubId)
        {
            return Result.Success();
        }

        bool clubExists = await _dbContext.Set<Club>().AnyAsync(c => c.ClubId == clubId, cancellationToken);

        if (!clubExists)
        {
            _logger.LogWarning("Club with Id {ClubId} was not found", clubId);
            return Result.Failure(ClubErrors.ClubNotFound);
        }

        return participation.Meet.IsInternational
            ? Result.Failure(MeetErrors.ClubOnInternationalMeet)
            : Result.Success();
    }
}
