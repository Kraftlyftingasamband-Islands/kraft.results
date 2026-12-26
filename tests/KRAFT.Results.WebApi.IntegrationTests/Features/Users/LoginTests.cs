using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[Collection(nameof(UsersCollection))]
public sealed class LoginTests(CollectionFixture fixture)
{
    private const string Path = "/users/login";

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();

    [Fact]
    public async Task ReturnsOk_WhenSuccessful()
    {
        // Arrange
        LoginCommand body = new LoginCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ReturnsOkAndHashesStoredPassword_WhenPlainTextPasswordWasStoredAfterApiStarted()
    {
        // Arrange
        string username = $"plain{Guid.NewGuid():N}"[..20];
        const string password = "plain-text-password";
        await fixture.ExecuteSqlAsync($"INSERT INTO dbo.Users (Username, Password, Email) VALUES ({username}, {password}, {username + "@email.com"})");
        LoginCommand body = new LoginCommandBuilder()
            .WithUsername(username)
            .WithPassword(password)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            List<string> stored = await fixture.SqlQueryAsync<string>($"SELECT Password AS Value FROM dbo.Users WHERE Username = {username}");
            Password storedPassword = Password.Parse(stored.ShouldHaveSingleItem());
            storedPassword.IsHashed.ShouldBeTrue();
            storedPassword.Verify(password).ShouldBeTrue();
        }
        finally
        {
            await fixture.ExecuteSqlAsync($"DELETE FROM dbo.Users WHERE Username = {username}");
        }
    }

    [Fact]
    public async Task ReturnsOkAndHashesStoredPassword_WhenStoredPlainTextPasswordHasFewerThanEightCharacters()
    {
        // Arrange
        string username = $"short{Guid.NewGuid():N}"[..20];
        const string password = "short";
        await fixture.ExecuteSqlAsync($"INSERT INTO dbo.Users (Username, Password, Email) VALUES ({username}, {password}, {username + "@email.com"})");
        LoginCommand body = new LoginCommandBuilder()
            .WithUsername(username)
            .WithPassword(password)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            List<string> stored = await fixture.SqlQueryAsync<string>($"SELECT Password AS Value FROM dbo.Users WHERE Username = {username}");
            Password storedPassword = Password.Parse(stored.ShouldHaveSingleItem());
            storedPassword.IsHashed.ShouldBeTrue();
            storedPassword.Verify(password).ShouldBeTrue();
        }
        finally
        {
            await fixture.ExecuteSqlAsync($"DELETE FROM dbo.Users WHERE Username = {username}");
        }
    }

    [Fact]
    public async Task Deserializes()
    {
        // Arrange
        LoginCommand body = new LoginCommandBuilder().Build();

        // Act
        HttpResponseMessage message = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);
        AuthenticatedResponse? response = await message.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);

        // Assert
        response.ShouldNotBeNull();
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenUsernameIsEmpty()
    {
        // Arrange
        LoginCommand body = new LoginCommandBuilder()
            .WithUsername(string.Empty)
            .Build();

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenUserDoesNotExist()
    {
        // Arrange
        LoginCommand body = new LoginCommandBuilder()
            .WithUsername(Guid.NewGuid().ToString())
            .Build();

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenPasswordIsEmpty()
    {
        // Arrange
        LoginCommand body = new LoginCommandBuilder()
            .WithPassword(string.Empty)
            .Build();

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenPasswordIsWrong()
    {
        // Arrange
        LoginCommand body = new LoginCommandBuilder()
            .WithPassword(Guid.NewGuid().ToString())
            .Build();

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsTokenOfAccount_WhenEmailIsGivenInAnotherLetterCase()
    {
        // Arrange
        CreateUserCommand user = new CreateUserCommandBuilder().Build();
        int userId = await CreateUserAsync(user);
        LoginCommand body = new LoginCommandBuilder()
            .WithUsername(user.Email.ToUpperInvariant())
            .WithPassword(user.Password)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await ReadTokenUserIdAsync(response)).ShouldBe(userId);
        }
        finally
        {
            await DeleteUserAsync(userId);
        }
    }

    [Fact]
    public async Task ReturnsTokenOfUsernameOwner_WhenInputIsOneAccountsUsernameAndAnothersEmail()
    {
        // Arrange
        string identifier = $"{Guid.NewGuid():N}@example.com";
        CreateUserCommand emailOwner = new CreateUserCommandBuilder().WithEmail(identifier).Build();
        int emailOwnerId = await CreateUserAsync(emailOwner);
        const string usernameOwnerPassword = "username-owner-password";
        await fixture.ExecuteSqlAsync($"INSERT INTO dbo.Users (Username, Password) VALUES ({identifier}, {usernameOwnerPassword})");
        LoginCommand body = new LoginCommandBuilder()
            .WithUsername(identifier)
            .WithPassword(usernameOwnerPassword)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            List<int> usernameOwnerId = await fixture.SqlQueryAsync<int>($"SELECT UserId AS Value FROM dbo.Users WHERE Username = {identifier}");
            (await ReadTokenUserIdAsync(response)).ShouldBe(usernameOwnerId.ShouldHaveSingleItem());
        }
        finally
        {
            await fixture.ExecuteSqlAsync($"DELETE FROM dbo.Users WHERE Username = {identifier}");
            await DeleteUserAsync(emailOwnerId);
        }
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenInputIsOneAccountsUsernameAndPasswordIsTheEmailOwners()
    {
        // Arrange
        string identifier = $"{Guid.NewGuid():N}@example.com";
        CreateUserCommand emailOwner = new CreateUserCommandBuilder().WithEmail(identifier).Build();
        int emailOwnerId = await CreateUserAsync(emailOwner);
        await fixture.ExecuteSqlAsync($"INSERT INTO dbo.Users (Username, Password) VALUES ({identifier}, {"username-owner-password"})");
        LoginCommand body = new LoginCommandBuilder()
            .WithUsername(identifier)
            .WithPassword(emailOwner.Password)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
        finally
        {
            await fixture.ExecuteSqlAsync($"DELETE FROM dbo.Users WHERE Username = {identifier}");
            await DeleteUserAsync(emailOwnerId);
        }
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenEmailDoesNotExist()
    {
        // Arrange
        LoginCommand body = new LoginCommandBuilder()
            .WithUsername($"{Guid.NewGuid():N}@example.com")
            .Build();

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenEmailIsGivenAndPasswordIsWrong()
    {
        // Arrange
        LoginCommand body = new LoginCommandBuilder()
            .WithUsername(Constants.TestUser.Email)
            .WithPassword(Guid.NewGuid().ToString())
            .Build();

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsOk_WhenAccountWithoutEmailLogsInWithUsername()
    {
        // Arrange
        string username = $"noemail{Guid.NewGuid():N}"[..20];
        const string password = "no-email-password";
        await fixture.ExecuteSqlAsync($"INSERT INTO dbo.Users (Username, Password) VALUES ({username}, {password})");
        LoginCommand body = new LoginCommandBuilder()
            .WithUsername(username)
            .WithPassword(password)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            await fixture.ExecuteSqlAsync($"DELETE FROM dbo.Users WHERE Username = {username}");
        }
    }

    private static async Task<int> ReadTokenUserIdAsync(HttpResponseMessage response)
    {
        AuthenticatedResponse? authenticated = await response.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
        string payload = authenticated.ShouldNotBeNull().AccessToken.Split('.')[1];
        using JsonDocument claims = JsonDocument.Parse(Base64Url.DecodeFromChars(payload));
        return int.Parse(claims.RootElement.GetProperty("sub").GetString()!, CultureInfo.InvariantCulture);
    }

    private async Task<int> CreateUserAsync(CreateUserCommand command)
    {
        HttpResponseMessage created = await _authorizedHttpClient.PostAsJsonAsync("/users", command, CancellationToken.None);
        created.EnsureSuccessStatusCode();
        CreatedUser? body = await created.Content.ReadFromJsonAsync<CreatedUser>(CancellationToken.None);
        return body.ShouldNotBeNull().UserId;
    }

    private async Task DeleteUserAsync(int userId) =>
        (await _authorizedHttpClient.DeleteAsync($"/users/{userId}", CancellationToken.None)).EnsureSuccessStatusCode();

    private sealed record CreatedUser(int UserId);
}
