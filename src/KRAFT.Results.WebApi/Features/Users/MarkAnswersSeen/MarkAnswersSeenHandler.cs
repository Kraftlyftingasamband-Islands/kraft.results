using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Services;

namespace KRAFT.Results.WebApi.Features.Users.MarkAnswersSeen;

// The caller has looked at their answers ("Mínar skráningar", or the athlete page a claim answer links to).
internal sealed class MarkAnswersSeenHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result> Handle(CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return Result.Failure(callerResult.Error);
        }

        callerResult.FromResult().MarkAnswersSeen(timeProvider.GetUtcNow().UtcDateTime);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
