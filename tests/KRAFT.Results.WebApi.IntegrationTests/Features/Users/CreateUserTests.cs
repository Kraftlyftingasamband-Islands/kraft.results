using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[Collection(nameof(UsersCollection))]
public sealed class CreateUserTests
{
    private const string Path = "/users";
    private const int ConcurrentRequests = 8;

    private readonly CollectionFixture _fixture;
    private readonly HttpClient _authorizedHttpClient;
    private readonly HttpClient _unauthorizedHttpClient;

    public CreateUserTests(CollectionFixture fixture)
    {
        _fixture = fixture;
        _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
        _unauthorizedHttpClient = fixture.Factory!.CreateClient();
    }

    [Fact]
    public async Task ReturnsCreated_WhenSuccessful()
    {
        // Arrange
        CreateUserCommand body = new CreateUserCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, body, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task CreatesOneUserAndAnswersConflict_WhenSameUsernameIsCreatedConcurrently()
    {
        // Arrange
        string username = Guid.NewGuid().ToString();
        IEnumerable<CreateUserCommand> commands = Enumerable.Range(0, ConcurrentRequests)
            .Select(_ => new CreateUserCommandBuilder().WithUsername(username).Build());

        // Act
        HttpResponseMessage[] responses = await Task.WhenAll(commands.Select(command =>
            _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None)));

        // Assert
        await ShouldBeOneCreatedAndConflictsAsync(responses, "Users.UserNameExists");
    }

    [Fact]
    public async Task CreatesOneUserAndAnswersConflict_WhenSameEmailIsCreatedConcurrently()
    {
        // Arrange
        string email = $"{Guid.NewGuid()}@example.com";
        IEnumerable<CreateUserCommand> commands = Enumerable.Range(0, ConcurrentRequests)
            .Select(_ => new CreateUserCommandBuilder().WithEmail(email).Build());

        // Act
        HttpResponseMessage[] responses = await Task.WhenAll(commands.Select(command =>
            _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None)));

        // Assert
        await ShouldBeOneCreatedAndConflictsAsync(responses, "Users.EmailExists");
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenHttpClientIsUnauthorized()
    {
        // Arrange
        CreateUserCommand command = new CreateUserCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsConflict_WithErrorCode_WhenUsernameExists()
    {
        // Arrange
        CreateUserCommand command = new CreateUserCommandBuilder()
            .WithUsername(Constants.TestUser.Username)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Users.UserNameExists");
    }

    [Fact]
    public async Task ReturnsConflict_WithErrorCode_WhenEmailExists()
    {
        // Arrange
        CreateUserCommand command = new CreateUserCommandBuilder()
            .WithEmail(Constants.TestUser.Email)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Users.EmailExists");
    }

    [Theory]
    [InlineData("")]
    public async Task ReturnsBadRequest_WhenUsernameIsInvalid(string username)
    {
        // Arrange
        CreateUserCommand command = new CreateUserCommandBuilder()
            .WithUsername(username)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("@")]
    [InlineData("name@example.com")]
    public async Task ReturnsBadRequest_WithErrorCode_WhenUsernameContainsAt(string username)
    {
        // Arrange
        CreateUserCommand command = new CreateUserCommandBuilder()
            .WithUsername(username)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Users.UserNameContainsAt");
    }

    [Fact]
    public async Task ReturnsConflict_WithErrorCode_WhenEmailEqualsExistingUsername()
    {
        // Arrange
        string legacyUsername = $"{Guid.NewGuid():N}@example.com";
        await _fixture.ExecuteSqlAsync($"INSERT INTO dbo.Users (Username, Password) VALUES ({legacyUsername}, {"legacy-password"})");
        CreateUserCommand command = new CreateUserCommandBuilder()
            .WithEmail(legacyUsername.ToUpperInvariant())
            .Build();

        try
        {
            // Act
            HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
            error.ShouldNotBeNull();
            error.Code.ShouldBe("Users.EmailExists");
        }
        finally
        {
            await _fixture.ExecuteSqlAsync($"DELETE FROM dbo.Users WHERE Username = {legacyUsername}");
        }
    }

    [Theory]
    [InlineData("")]
    public async Task ReturnsBadRequest_WhenFirstNameIsInvalid(string username)
    {
        // Arrange
        CreateUserCommand command = new CreateUserCommandBuilder()
            .WithFirstName(username)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("")]
    public async Task ReturnsBadRequest_WhenLastNameIsInvalid(string username)
    {
        // Arrange
        CreateUserCommand command = new CreateUserCommandBuilder()
            .WithLastName(username)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("")]
    [InlineData("@")]
    [InlineData("a@")]
    [InlineData("@a")]
    public async Task ReturnsBadRequest_WhenEmailIsInvalid(string username)
    {
        // Arrange
        CreateUserCommand command = new CreateUserCommandBuilder()
            .WithEmail(username)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("")]
    public async Task ReturnsBadRequest_WhenPasswordIsInvalid(string username)
    {
        // Arrange
        CreateUserCommand command = new CreateUserCommandBuilder()
            .WithPassword(username)
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnsBadRequest_WithTooShortCode_WhenPasswordHasSevenCharacters()
    {
        // Arrange
        CreateUserCommand command = new CreateUserCommandBuilder()
            .WithPassword("1234567")
            .Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Password.TooShort");
    }

    private static async Task ShouldBeOneCreatedAndConflictsAsync(HttpResponseMessage[] responses, string conflictCode)
    {
        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);

        foreach (HttpResponseMessage response in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
            error.ShouldNotBeNull();
            error.Code.ShouldBe(conflictCode);
        }
    }
}
