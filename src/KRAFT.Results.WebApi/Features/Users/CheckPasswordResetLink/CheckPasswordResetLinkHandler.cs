using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Users.CheckPasswordResetLink;

internal sealed class CheckPasswordResetLinkHandler
{
    private readonly ResultsDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public CheckPasswordResetLinkHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<Result> Handle(CheckPasswordResetLinkCommand command, CancellationToken cancellationToken)
    {
        Result<PasswordResetLink> link = await _dbContext.GetUsablePasswordResetLinkAsync(
            command.Token, _timeProvider.GetUtcNow().UtcDateTime, cancellationToken);

        return link.IsFailure ? Result.Failure(link.Error) : Result.Success();
    }
}
