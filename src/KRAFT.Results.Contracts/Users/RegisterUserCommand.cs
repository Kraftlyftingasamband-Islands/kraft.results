namespace KRAFT.Results.Contracts.Users;

public sealed record class RegisterUserCommand(
    string UserName,
    string FirstName,
    string LastName,
    string Email,
    string Password);
