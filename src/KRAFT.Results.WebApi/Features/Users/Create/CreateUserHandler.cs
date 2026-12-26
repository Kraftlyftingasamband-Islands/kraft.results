using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Users.Create;

internal sealed class CreateUserHandler
{
    private readonly ILogger<CreateUserHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly IHttpContextService _httpContextService;

    public CreateUserHandler(ILogger<CreateUserHandler> logger, ResultsDbContext dbContext, IHttpContextService httpContextService)
    {
        _logger = logger;
        _dbContext = dbContext;
        _httpContextService = httpContextService;
    }

    public async Task<Result<int>> Handle(CreateUserCommand command, CancellationToken cancellationToken)
    {
        Result<User> creatorResult = await _dbContext.GetUserAsync(_httpContextService, cancellationToken);

        if (creatorResult.IsFailure)
        {
            return creatorResult.Error;
        }

        User creator = creatorResult.FromResult();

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

        Result<User> user = User.Create(
            creator: creator,
            userName: command.UserName,
            firstName: command.FirstName,
            lastName: command.LastName,
            email: email,
            password: password);

        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await _dbContext.Set<User>().AnyAsync(x => x.Username == command.UserName, cancellationToken))
        {
            _logger.LogWarning("Username {Username} already exists", command.UserName);
            return UserErrors.UserNameExists;
        }

        string newEmail = email.FromResult();

        // An e-mail equal to another account's username would be unreachable at login, where the username wins.
        if (await _dbContext.Set<User>().AnyAsync(x => x.Email == newEmail || x.Username == newEmail, cancellationToken))
        {
            _logger.LogWarning("User e-mail {Email} already exists", command.Email);
            return UserErrors.EmailExists;
        }

        _dbContext.Set<User>().Add(user);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UserIndexes.ConflictOf(ex) is Error conflict)
        {
            _logger.LogWarning(ex, "Another user took the username {Username} or its e-mail while this one was being created", command.UserName);
            return conflict;
        }

        _logger.LogInformation("User {Username} created", command.UserName);

        return user.FromResult().UserId;
    }
}
