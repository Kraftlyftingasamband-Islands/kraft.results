using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users.Infrastructure;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Users.Login;

internal sealed class LoginHandler
{
    private readonly ILogger<LoginHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly TokenProvider _tokenProvider;
    private readonly TimeProvider _timeProvider;

    public LoginHandler(ILogger<LoginHandler> logger, ResultsDbContext dbContext, TokenProvider tokenProvider, TimeProvider timeProvider)
    {
        _logger = logger;
        _dbContext = dbContext;
        _tokenProvider = tokenProvider;
        _timeProvider = timeProvider;
    }

    public async Task<Result<AuthenticatedResponse>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Username) || string.IsNullOrWhiteSpace(command.Password))
        {
            return UserErrors.InvalidUsernameOrPassword;
        }

        if (await FindByUsernameOrEmailAsync(command.Username, cancellationToken) is not User user)
        {
            _logger.LogWarning("Login attempt with invalid username or e-mail: {Username}", command.Username);
            return UserErrors.InvalidUsernameOrPassword;
        }

        if (!user.Password.IsHashed)
        {
            _logger.LogInformation("Migrating password hash for user: {Username}", command.Username);
            user.Password = Password.HashStored(user.Password);
        }

        if (!user.Password.Verify(command.Password))
        {
            _logger.LogWarning("Login attempt with invalid password for username: {Username}", command.Username);
            return UserErrors.InvalidUsernameOrPassword;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        string token = _tokenProvider.CreateToken(user, _timeProvider.GetUtcNow());

        return new AuthenticatedResponse(token, string.Empty);
    }

    // A username match wins over an e-mail match, so a legacy username that equals another account's
    // e-mail keeps working (DOMAIN.md § User, "Account identification"). Letter case is ignored by the
    // database collation.
    private async Task<User?> FindByUsernameOrEmailAsync(string identifier, CancellationToken cancellationToken)
    {
        IQueryable<User> users = _dbContext.Set<User>()
            .Include(x => x.UserRoles)
            .ThenInclude(x => x.Role);

        return await users.FirstOrDefaultAsync(x => x.Username == identifier, cancellationToken)
            ?? await users.FirstOrDefaultAsync(x => x.Email == identifier, cancellationToken);
    }
}
