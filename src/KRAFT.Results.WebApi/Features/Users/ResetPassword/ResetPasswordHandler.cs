using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Users.ResetPassword;

internal sealed class ResetPasswordHandler
{
    private readonly ILogger<ResetPasswordHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public ResetPasswordHandler(ILogger<ResetPasswordHandler> logger, ResultsDbContext dbContext, TimeProvider timeProvider)
    {
        _logger = logger;
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<Result> Handle(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;

        Result<PasswordResetLink> linkResult = await _dbContext.GetUsablePasswordResetLinkAsync(command.Token, now, cancellationToken);

        if (linkResult.IsFailure)
        {
            return Result.Failure(linkResult.Error);
        }

        PasswordResetLink link = linkResult.FromResult();

        User user = await _dbContext.Set<User>()
            .FirstAsync(x => x.UserId == link.UserId, cancellationToken);

        Result reset = user.ResetPassword(command.NewPassword, command.ConfirmNewPassword, now);

        if (reset.IsFailure)
        {
            _logger.LogWarning("Failed to reset password for user '{Username}': {ErrorCode}", user.Username, reset.Error.Code);
            return reset;
        }

        Result used = link.Use(now);

        if (used.IsFailure)
        {
            return used;
        }

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            _logger.LogWarning(exception, "Password reset link for user '{Username}' was used by another request", user.Username);
            return UserErrors.PasswordResetLinkDead;
        }

        _logger.LogInformation("Password reset for user '{Username}'", user.Username);

        return Result.Success();
    }
}
