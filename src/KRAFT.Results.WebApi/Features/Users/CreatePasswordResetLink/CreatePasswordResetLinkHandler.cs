using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Users.CreatePasswordResetLink;

internal sealed class CreatePasswordResetLinkHandler
{
    private readonly ILogger<CreatePasswordResetLinkHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public CreatePasswordResetLinkHandler(ILogger<CreatePasswordResetLinkHandler> logger, ResultsDbContext dbContext, TimeProvider timeProvider)
    {
        _logger = logger;
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<Result<CreatedPasswordResetLink>> Handle(int userId, CancellationToken cancellationToken)
    {
        User? user = await _dbContext.Set<User>()
            .FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);

        if (user is null)
        {
            _logger.LogWarning("User with id '{UserId}' was not found", userId);
            return UserErrors.UserNotFound;
        }

        // A new link replaces the user's older ones (DOMAIN.md § User, "Password reset links").
        List<PasswordResetLink> older = await _dbContext.Set<PasswordResetLink>()
            .Where(x => x.UserId == userId)
            .ToListAsync(cancellationToken);
        _dbContext.Set<PasswordResetLink>().RemoveRange(older);

        PasswordResetToken token = PasswordResetToken.Generate();
        PasswordResetLink link = PasswordResetLink.Create(user, token, _timeProvider.GetUtcNow().UtcDateTime);
        _dbContext.Set<PasswordResetLink>().Add(link);

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Password reset link created for user '{Username}'", user.Username);

        return new CreatedPasswordResetLink(token.Value, DateTime.SpecifyKind(link.ExpiresOn, DateTimeKind.Utc));
    }
}
