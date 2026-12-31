using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.SetPlace;

internal sealed class SetPlaceHandler(
    ILogger<SetPlaceHandler> logger,
    ResultsDbContext dbContext,
    IHttpContextService httpContextService)
{
    private readonly ILogger<SetPlaceHandler> _logger = logger;
    private readonly ResultsDbContext _dbContext = dbContext;
    private readonly IHttpContextService _httpContextService = httpContextService;

    public async Task<Result> Handle(int meetId, int participationId, SetPlaceCommand command, CancellationToken cancellationToken)
    {
        Result<TypedPlace> placeResult = TypedPlace.Create(command.Place);

        if (placeResult.IsFailure)
        {
            return Result.Failure(placeResult.Error);
        }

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

        Result changed = participation.SetPlace(placeResult.FromResult(), userResult.FromResult().Username);

        if (changed.IsFailure)
        {
            return changed;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Set the place of participation {ParticipationId} in meet {MeetId}", participationId, meetId);

        return Result.Success();
    }
}
