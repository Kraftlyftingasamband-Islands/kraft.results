using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.PublishResults;

// Sets only the publishing switch, so a press on the meet page cannot overwrite what another admin saved meanwhile.
internal sealed class PublishResultsHandler(ILogger<PublishResultsHandler> logger, ResultsDbContext dbContext, IHttpContextService httpContextService)
{
    public async Task<Result> Handle(string slug, CancellationToken cancellationToken)
    {
        Result<User> modifierResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (modifierResult.IsFailure)
        {
            return modifierResult.Error;
        }

        Meet? meet = await dbContext.Set<Meet>()
            .Where(x => x.Slug == slug)
            .FirstOrDefaultAsync(cancellationToken);

        if (meet is null)
        {
            logger.LogWarning("Meet with slug '{Slug}' was not found", slug);
            return MeetErrors.MeetNotFound;
        }

        meet.PublishResults(modifierResult.FromResult());
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
