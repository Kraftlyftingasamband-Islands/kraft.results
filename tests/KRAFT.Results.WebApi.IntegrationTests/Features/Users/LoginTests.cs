using System.Net;
using System.Net.Http.Json;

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
}
