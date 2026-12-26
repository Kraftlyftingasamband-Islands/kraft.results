using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users.Infrastructure;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Users.Register;

internal sealed class RegisterUserHandler
{
    private readonly ILogger<RegisterUserHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly TokenProvider _tokenProvider;
    private readonly TimeProvider _timeProvider;

    public RegisterUserHandler(ILogger<RegisterUserHandler> logger, ResultsDbContext dbContext, TokenProvider tokenProvider, TimeProvider timeProvider)
    {
        _logger = logger;
        _dbContext = dbContext;
        _tokenProvider = tokenProvider;
        _timeProvider = timeProvider;
    }

    public async Task<Result<AuthenticatedResponse>> Handle(RegisterUserCommand command, CancellationToken cancellationToken)
    {
        Result<Email> email = Email.Create(command.Email);

        if (email.IsFailure)
        {
            return email.Error;
        }

        Result<Password> password = Password.Hash(command.Password);

        if (password.IsFailure)
        {
            return password.Error;
        }

        Result<User> userResult = User.Register(
            userName: command.UserName,
            firstName: command.FirstName,
            lastName: command.LastName,
            email: email,
            password: password);

        if (userResult.IsFailure)
        {
            return userResult.Error;
        }

        User user = userResult.FromResult();

        if (await _dbContext.Set<User>().AnyAsync(x => x.Username == user.Username, cancellationToken))
        {
            _logger.LogWarning("Registration with an existing username {Username}", command.UserName);
            return UserErrors.UserNameExists;
        }

        string newEmail = email.FromResult();

        // An e-mail equal to another account's username would be unreachable at login, where the username wins.
        if (await _dbContext.Set<User>().AnyAsync(x => x.Email == newEmail || x.Username == newEmail, cancellationToken))
        {
            _logger.LogWarning("Registration with an existing e-mail for username {Username}", command.UserName);
            return UserErrors.EmailExists;
        }

        _dbContext.Set<User>().Add(user);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UserIndexes.ConflictOf(ex) is Error conflict)
        {
            _logger.LogWarning(ex, "Another user took the username {Username} or its e-mail while this one was registering", command.UserName);
            return conflict;
        }

        _logger.LogInformation("User {Username} registered", command.UserName);

        return new AuthenticatedResponse(_tokenProvider.CreateToken(user, _timeProvider.GetUtcNow()), string.Empty);
    }
}
