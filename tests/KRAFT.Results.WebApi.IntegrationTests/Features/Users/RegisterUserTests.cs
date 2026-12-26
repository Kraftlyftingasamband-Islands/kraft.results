using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[Collection(nameof(UsersCollection))]
public sealed class RegisterUserTests(CollectionFixture fixture)
{
    private const string Path = "/users/register";

    private readonly HttpClient _anonymousClient = fixture.Factory!.CreateClient();
    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();

    [Fact]
    public async Task ReturnsTokenThatSignsInTheNewUser_WhenSuccessful()
    {
        // Arrange
        RegisterUserCommand command = new RegisterUserCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _anonymousClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AuthenticatedResponse? token = await response.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
        token.ShouldNotBeNull();
        using HttpRequestMessage me = new(HttpMethod.Get, "/users/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        HttpResponseMessage meResponse = await _anonymousClient.SendAsync(me, CancellationToken.None);
        meResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CreatesUserWithoutAnyRole()
    {
        // Arrange
        RegisterUserCommand command = new RegisterUserCommandBuilder().Build();

        // Act
        await _anonymousClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        List<UserSummary>? users = await _authorizedHttpClient.GetFromJsonAsync<List<UserSummary>>("/users", CancellationToken.None);
        UserSummary user = users!.Single(u => u.Email == command.Email);
        user.Roles.ShouldBeEmpty();
    }

    [Fact]
    public async Task MarksUserAsSelfRegisteredAndItsOwnCreator()
    {
        // Arrange
        RegisterUserCommand command = new RegisterUserCommandBuilder().Build();

        // Act
        await _anonymousClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        List<bool> selfRegistered = await fixture.SqlQueryAsync<bool>($"SELECT IsSelfRegistered AS Value FROM dbo.Users WHERE Username = {command.UserName}");
        selfRegistered.ShouldHaveSingleItem().ShouldBeTrue();
        List<string> createdBy = await fixture.SqlQueryAsync<string>($"SELECT CreatedBy AS Value FROM dbo.Users WHERE Username = {command.UserName}");
        createdBy.ShouldHaveSingleItem().ShouldBe(command.UserName);
    }

    [Fact]
    public async Task LeavesAdminCreatedUserNotSelfRegistered()
    {
        // Arrange
        CreateUserCommand command = new CreateUserCommandBuilder().WithPassword("long-enough-password").Build();

        // Act
        await _authorizedHttpClient.PostAsJsonAsync("/users", command, CancellationToken.None);

        // Assert
        List<bool> selfRegistered = await fixture.SqlQueryAsync<bool>($"SELECT IsSelfRegistered AS Value FROM dbo.Users WHERE Username = {command.UserName}");
        selfRegistered.ShouldHaveSingleItem().ShouldBeFalse();
    }

    [Fact]
    public async Task ReturnsConflict_WithErrorCode_WhenUsernameExists()
    {
        // Arrange
        RegisterUserCommand command = new RegisterUserCommandBuilder()
            .WithUsername(Constants.TestUser.Username)
            .Build();

        // Act
        HttpResponseMessage response = await _anonymousClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.Conflict, "Users.UserNameExists");
    }

    [Fact]
    public async Task ReturnsConflict_WithErrorCode_WhenEmailExists()
    {
        // Arrange
        RegisterUserCommand command = new RegisterUserCommandBuilder()
            .WithEmail(Constants.TestUser.Email.ToUpperInvariant())
            .Build();

        // Act
        HttpResponseMessage response = await _anonymousClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.Conflict, "Users.EmailExists");
    }

    [Fact]
    public async Task ReturnsConflict_WithErrorCode_WhenEmailEqualsExistingUsername()
    {
        // Arrange
        string legacyUsername = $"{Guid.NewGuid():N}@example.com";
        await fixture.ExecuteSqlAsync($"INSERT INTO dbo.Users (Username, Password) VALUES ({legacyUsername}, {"legacy-password"})");
        RegisterUserCommand command = new RegisterUserCommandBuilder()
            .WithEmail(legacyUsername)
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _anonymousClient.PostAsJsonAsync(Path, command, CancellationToken.None);

            // Assert
            await ShouldBeErrorAsync(response, HttpStatusCode.Conflict, "Users.EmailExists");
        }
        finally
        {
            await fixture.ExecuteSqlAsync($"DELETE FROM dbo.Users WHERE Username = {legacyUsername}");
        }
    }

    [Fact]
    public async Task ReturnsBadRequest_WithErrorCode_WhenUsernameContainsAt()
    {
        // Arrange
        RegisterUserCommand command = new RegisterUserCommandBuilder()
            .WithUsername("sigga@example.com")
            .Build();

        // Act
        HttpResponseMessage response = await _anonymousClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.BadRequest, "Users.UserNameContainsAt");
    }

    [Fact]
    public async Task ReturnsBadRequest_WithErrorCode_WhenPasswordHasSevenCharacters()
    {
        // Arrange
        RegisterUserCommand command = new RegisterUserCommandBuilder()
            .WithPassword("1234567")
            .Build();

        // Act
        HttpResponseMessage response = await _anonymousClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.BadRequest, "Password.TooShort");
    }

    [Theory]
    [InlineData("username", "Users.UserNameEmpty")]
    [InlineData("firstName", "Users.FirstNameEmpty")]
    [InlineData("lastName", "Users.LastNameEmpty")]
    [InlineData("email", "Email.Empty")]
    [InlineData("password", "Password.Empty")]
    public async Task ReturnsBadRequest_WithErrorCode_WhenFieldIsMissing(string field, string expectedCode)
    {
        // Arrange
        RegisterUserCommandBuilder builder = new();
        _ = field switch
        {
            "username" => builder.WithUsername(string.Empty),
            "firstName" => builder.WithFirstName(string.Empty),
            "lastName" => builder.WithLastName(string.Empty),
            "email" => builder.WithEmail(string.Empty),
            _ => builder.WithPassword(string.Empty),
        };
        RegisterUserCommand command = builder.Build();

        // Act
        HttpResponseMessage response = await _anonymousClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.BadRequest, expectedCode);
    }

    [Theory]
    [InlineData("username", "Users.UserNameTooLong")]
    [InlineData("firstName", "Users.FirstNameTooLong")]
    [InlineData("lastName", "Users.LastNameTooLong")]
    [InlineData("email", "Email.TooLong")]
    public async Task ReturnsBadRequest_WithErrorCode_WhenFieldIsTooLongForItsColumn(string field, string expectedCode)
    {
        // Arrange
        RegisterUserCommandBuilder builder = new();
        _ = field switch
        {
            "username" => builder.WithUsername(new string('u', 51)),
            "firstName" => builder.WithFirstName(new string('f', 51)),
            "lastName" => builder.WithLastName(new string('l', 51)),
            _ => builder.WithEmail($"{new string('e', 89)}@example.com"),
        };
        RegisterUserCommand command = builder.Build();

        // Act
        HttpResponseMessage response = await _anonymousClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.BadRequest, expectedCode);
    }

    [Fact]
    public async Task CreatesNothing_WhenRequestIsRejected()
    {
        // Arrange
        RegisterUserCommand command = new RegisterUserCommandBuilder()
            .WithPassword("short")
            .Build();

        // Act
        await _anonymousClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        List<int> count = await fixture.SqlQueryAsync<int>($"SELECT COUNT(*) AS Value FROM dbo.Users WHERE Username = {command.UserName}");
        count.ShouldHaveSingleItem().ShouldBe(0);
    }

    private static async Task ShouldBeErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe(code);
    }
}
