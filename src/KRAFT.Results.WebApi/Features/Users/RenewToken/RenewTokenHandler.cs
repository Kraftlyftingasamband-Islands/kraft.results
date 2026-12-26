using System.Globalization;
using System.Security.Claims;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;

namespace KRAFT.Results.WebApi.Features.Users.RenewToken;

// Each renewal reads the roles from the database, so a token never carries rights the user lost more than one
// token lifetime ago (docs/adr/0007-club-admin-rights-from-database.md).
internal sealed class RenewTokenHandler
{
    // A login is renewed for at most this long (DOMAIN.md § User, "Login renewal").
    internal static readonly TimeSpan LoginLifetime = TimeSpan.FromHours(12);

    private readonly ILogger<RenewTokenHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly TokenProvider _tokenProvider;
    private readonly TimeProvider _timeProvider;

    public RenewTokenHandler(ILogger<RenewTokenHandler> logger, ResultsDbContext dbContext, TokenProvider tokenProvider, TimeProvider timeProvider)
    {
        _logger = logger;
        _dbContext = dbContext;
        _tokenProvider = tokenProvider;
        _timeProvider = timeProvider;
    }

    public async Task<Result<AuthenticatedResponse>> Handle(ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (UserIdOf(caller) is not int userId)
        {
            return UserErrors.RenewalRefused;
        }

        // A token issued before the login time was written into tokens cannot show how old its login is.
        if (LoginTimeOf(caller) is not DateTimeOffset loginTime)
        {
            _logger.LogInformation("Renewal refused for user {UserId}: the token has no login time", userId);
            return UserErrors.RenewalRefused;
        }

        if (_timeProvider.GetUtcNow() >= loginTime + LoginLifetime)
        {
            _logger.LogInformation("Renewal refused for user {UserId}: the login is older than {LoginLifetime}", userId, LoginLifetime);
            return UserErrors.RenewalRefused;
        }

        User? user = await _dbContext.Set<User>()
            .Include(x => x.UserRoles)
            .ThenInclude(x => x.Role)
            .FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);

        if (user is null)
        {
            _logger.LogInformation("Renewal refused for user {UserId}: the user no longer exists", userId);
            return UserErrors.RenewalRefused;
        }

        if (user.PasswordChangedSince(loginTime))
        {
            _logger.LogInformation("Renewal refused for user {UserId}: the password changed since the login", userId);
            return UserErrors.RenewalRefused;
        }

        return new AuthenticatedResponse(_tokenProvider.CreateToken(user, loginTime), string.Empty);
    }

    private static int? UserIdOf(ClaimsPrincipal caller) =>
        int.TryParse(caller.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.None, CultureInfo.InvariantCulture, out int userId)
            ? userId
            : null;

    private static DateTimeOffset? LoginTimeOf(ClaimsPrincipal caller) =>
        long.TryParse(caller.FindFirstValue(JwtRegisteredClaimNames.AuthTime), NumberStyles.Integer, CultureInfo.InvariantCulture, out long seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
}
