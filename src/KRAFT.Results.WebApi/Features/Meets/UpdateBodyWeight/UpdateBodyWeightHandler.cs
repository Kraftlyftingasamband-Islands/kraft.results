using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.UpdateBodyWeight;

internal sealed class UpdateBodyWeightHandler
{
    private readonly ILogger<UpdateBodyWeightHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly IHttpContextService _httpContextService;
    private readonly WeightCategoryResolver _weightCategoryResolver;

    public UpdateBodyWeightHandler(
        ILogger<UpdateBodyWeightHandler> logger,
        ResultsDbContext dbContext,
        IHttpContextService httpContextService,
        WeightCategoryResolver weightCategoryResolver)
    {
        _weightCategoryResolver = weightCategoryResolver;
        _logger = logger;
        _dbContext = dbContext;
        _httpContextService = httpContextService;
    }

    public async Task<Result> Handle(
        int meetId,
        int participationId,
        UpdateBodyWeightCommand command,
        CancellationToken cancellationToken)
    {
        Participation? participation = await _dbContext.Set<Participation>()
            .Include(p => p.Meet)
            .Include(p => p.Athlete)
            .Include(p => p.AgeCategory)
            .FirstOrDefaultAsync(
                p => p.ParticipationId == participationId && p.MeetId == meetId,
                cancellationToken);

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

        User user = userResult.FromResult();

        Result<BodyWeight> bodyWeightResult = BodyWeight.Create(command.BodyWeight);

        if (bodyWeightResult.IsFailure)
        {
            return Result.Failure(bodyWeightResult.Error);
        }

        int weightCategoryId = participation.WeightCategoryId;

        if (bodyWeightResult.FromResult().Value != participation.Weight.Value)
        {
            WeightCategory? weightCategory = await _weightCategoryResolver.ResolveAsync(
                participation.Meet.StartDate,
                participation.Athlete.Gender,
                participation.AgeCategory.Slug ?? string.Empty,
                command.BodyWeight,
                cancellationToken);

            if (weightCategory is null)
            {
                _logger.LogWarning("No matching weight category for body weight {BodyWeight}", command.BodyWeight);
                return MeetErrors.NoMatchingWeightCategory;
            }

            weightCategoryId = weightCategory.WeightCategoryId;
        }

        Result updateResult = participation.UpdateBodyWeight(command.BodyWeight, weightCategoryId, user.Username);

        if (updateResult.IsFailure)
        {
            return updateResult;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Updated body weight for participation {ParticipationId} in meet {MeetId} to {BodyWeight}",
            participationId,
            meetId,
            command.BodyWeight);

        return Result.Success();
    }
}
