using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.RemovePlace;

internal sealed class RemovePlaceHandler(
    ILogger<RemovePlaceHandler> logger,
    ResultsDbContext dbContext,
    IHttpContextService httpContextService)
{
    private readonly ILogger<RemovePlaceHandler> _logger = logger;
    private readonly ResultsDbContext _dbContext = dbContext;
    private readonly IHttpContextService _httpContextService = httpContextService;

    public async Task<Result> Handle(int meetId, int participationId, CancellationToken cancellationToken)
    {
        Participation? participation = await _dbContext.Set<Participation>()
            .Include(p => p.Meet)
            .Where(p => p.ParticipationId == participationId)
            .Where(p => p.MeetId == meetId)
            .FirstOrDefaultAsync(cancellationToken);

        if (participation is null)
        {
            _logger.LogWarning("Participation {ParticipationId} in meet {MeetId} was not found", participationId, meetId);
            return MeetErrors.ParticipationNotFound;
        }

        Result<User> userResult = await _dbContext.GetUserAsync(_httpContextService, cancellationToken);

        if (userResult.IsFailure)
        {
            return Result.Failure(userResult.Error);
        }

        Result changed = participation.RemovePlace(userResult.FromResult().Username);

        if (changed.IsFailure)
        {
            return changed;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Removed the place of participation {ParticipationId} in meet {MeetId}", participationId, meetId);

        return Result.Success();
    }
}
