using KRAFT.Results.Contracts.Users;

namespace KRAFT.Results.WebApi.IntegrationTests.Builders;

internal sealed class RegisterUserCommandBuilder
{
    private string _username = $"reg{Guid.NewGuid():N}"[..20];
    private string _firstName = "Sigríður";
    private string _lastName = "Jónsdóttir";
    private string _email = $"{Guid.NewGuid():N}@example.com";
    private string _password = "long-enough-password";

    public RegisterUserCommandBuilder WithUsername(string username)
    {
        _username = username;
        return this;
    }

    public RegisterUserCommandBuilder WithFirstName(string firstName)
    {
        _firstName = firstName;
        return this;
    }

    public RegisterUserCommandBuilder WithLastName(string lastName)
    {
        _lastName = lastName;
        return this;
    }

    public RegisterUserCommandBuilder WithEmail(string email)
    {
        _email = email;
        return this;
    }

    public RegisterUserCommandBuilder WithPassword(string password)
    {
        _password = password;
        return this;
    }

    public RegisterUserCommand Build() =>
        new(_username, _firstName, _lastName, _email, _password);
}
