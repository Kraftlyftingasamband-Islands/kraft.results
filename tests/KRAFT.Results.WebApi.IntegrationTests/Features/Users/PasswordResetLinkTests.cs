using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[Collection(nameof(UsersCollection))]
public sealed class PasswordResetLinkTests(CollectionFixture fixture) : IAsyncDisposable
{
    private const string CheckPath = "/users/password-reset/check";
    private const string ResetPath = "/users/password-reset";
    private const string NewPassword = "BrandNewPassword123";

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _visitor = fixture.Factory!.CreateClient();
    private readonly List<IAsyncDisposable> _disposables = [];

    public async ValueTask DisposeAsync()
    {
        foreach (IAsyncDisposable disposable in Enumerable.Reverse(_disposables))
        {
            await disposable.DisposeAsync();
        }

        _admin.Dispose();
        _visitor.Dispose();
    }

    [Fact]
    public async Task CreateReturnsTokenExpiringInTwentyFourHours_ForAdmin()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        DateTime before = DateTime.UtcNow;

        // Act
        HttpResponseMessage response = await _admin.PostAsync(CreatePath(user.UserId), null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        CreatedPasswordResetLink? link = await response.Content.ReadFromJsonAsync<CreatedPasswordResetLink>(CancellationToken.None);
        link.ShouldNotBeNull();
        link.Token.ShouldNotBeNullOrWhiteSpace();
        link.ExpiresAt.ShouldBe(before.AddHours(24), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task CreateReturnsNotFound_ForUnknownUser()
    {
        // Act
        HttpResponseMessage response = await _admin.PostAsync(CreatePath(int.MaxValue), null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error!.Code.ShouldBe("Users.NotFound");
    }

    [Fact]
    public async Task CreateReturnsForbidden_ForNonAdmin()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        using HttpClient nonAdmin = fixture.CreateNonAdminAuthorizedHttpClient();

        // Act
        HttpResponseMessage response = await nonAdmin.PostAsync(CreatePath(user.UserId), null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateReturnsUnauthorized_ForVisitor()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();

        // Act
        HttpResponseMessage response = await _visitor.PostAsync(CreatePath(user.UserId), null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CheckReturnsOk_ForNewLink()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string token = await CreateLinkAsync(user.UserId);

        // Act
        HttpResponseMessage response = await CheckAsync(_visitor, token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CheckReturnsDeadLink_ForUnknownToken()
    {
        // Act
        HttpResponseMessage response = await CheckAsync(_visitor, "not-a-real-token");

        // Assert
        await ShouldBeDeadLinkAsync(response);
    }

    [Fact]
    public async Task CheckReturnsDeadLink_ForEmptyToken()
    {
        // Act
        HttpResponseMessage response = await CheckAsync(_visitor, string.Empty);

        // Assert
        await ShouldBeDeadLinkAsync(response);
    }

    [Fact]
    public async Task CheckReturnsDeadLink_ForReplacedLink()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string older = await CreateLinkAsync(user.UserId);
        await CreateLinkAsync(user.UserId);

        // Act
        HttpResponseMessage response = await CheckAsync(_visitor, older);

        // Assert
        await ShouldBeDeadLinkAsync(response);
    }

    [Fact]
    public async Task CheckReturnsOk_ForTheNewestLink_AfterReplacement()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        await CreateLinkAsync(user.UserId);
        string newer = await CreateLinkAsync(user.UserId);

        // Act
        HttpResponseMessage response = await CheckAsync(_visitor, newer);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CheckKeepsAnotherUsersLinkWorking_WhenANewLinkIsCreated()
    {
        // Arrange
        ClaimTestUser first = await CreateUserAsync();
        ClaimTestUser second = await CreateUserAsync();
        string firstToken = await CreateLinkAsync(first.UserId);
        await CreateLinkAsync(second.UserId);

        // Act
        HttpResponseMessage response = await CheckAsync(_visitor, firstToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CheckReturnsOk_JustBeforeTwentyFourHours()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string token = await CreateLinkAsync(user.UserId);
        ManualTimeProvider clock = new();
        clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromMinutes(1));

        // Act
        HttpResponseMessage response = await CheckAsync(CreateClientWithClock(clock), token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CheckReturnsDeadLink_TwentyFourHoursAfterCreation()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string token = await CreateLinkAsync(user.UserId);
        ManualTimeProvider clock = new();
        clock.Advance(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));

        // Act
        HttpResponseMessage response = await CheckAsync(CreateClientWithClock(clock), token);

        // Assert
        await ShouldBeDeadLinkAsync(response);
    }

    [Fact]
    public async Task CheckReturnsDeadLink_AfterTheLinkWasUsed()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string token = await CreateLinkAsync(user.UserId);
        (await ResetAsync(_visitor, token, NewPassword, NewPassword)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await CheckAsync(_visitor, token);

        // Assert
        await ShouldBeDeadLinkAsync(response);
    }

    [Fact]
    public async Task ResetLetsTheUserLogInWithTheNewPassword()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string token = await CreateLinkAsync(user.UserId);

        // Act
        HttpResponseMessage response = await ResetAsync(_visitor, token, NewPassword, NewPassword);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginAsync(user.Command.UserName, NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginAsync(user.Command.UserName, user.Command.Password)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ResetWorksForASignedInUser()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string token = await CreateLinkAsync(user.UserId);

        // Act
        HttpResponseMessage response = await ResetAsync(user.Client, token, NewPassword, NewPassword);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetReturnsDeadLink_WhenTheLinkIsUsedASecondTime()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string token = await CreateLinkAsync(user.UserId);
        (await ResetAsync(_visitor, token, NewPassword, NewPassword)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await ResetAsync(_visitor, token, "YetAnotherPassword1", "YetAnotherPassword1");

        // Assert
        await ShouldBeDeadLinkAsync(response);
        (await LoginAsync(user.Command.UserName, NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetReturnsDeadLink_ForReplacedLink()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string older = await CreateLinkAsync(user.UserId);
        await CreateLinkAsync(user.UserId);

        // Act
        HttpResponseMessage response = await ResetAsync(_visitor, older, NewPassword, NewPassword);

        // Assert
        await ShouldBeDeadLinkAsync(response);
        (await LoginAsync(user.Command.UserName, user.Command.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetReturnsDeadLink_TwentyFourHoursAfterCreation()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string token = await CreateLinkAsync(user.UserId);
        ManualTimeProvider clock = new();
        clock.Advance(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));

        // Act
        HttpResponseMessage response = await ResetAsync(CreateClientWithClock(clock), token, NewPassword, NewPassword);

        // Assert
        await ShouldBeDeadLinkAsync(response);
    }

    [Fact]
    public async Task ResetReturnsDeadLink_ForUnknownToken()
    {
        // Act
        HttpResponseMessage response = await ResetAsync(_visitor, "not-a-real-token", NewPassword, NewPassword);

        // Assert
        await ShouldBeDeadLinkAsync(response);
    }

    [Fact]
    public async Task ResetReturnsPasswordsDoNotMatch_AndKeepsTheLinkWorking()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string token = await CreateLinkAsync(user.UserId);

        // Act
        HttpResponseMessage response = await ResetAsync(_visitor, token, NewPassword, "SomethingElse123");

        // Assert
        await ShouldBeErrorAsync(response, "Users.PasswordsDoNotMatch");
        (await CheckAsync(_visitor, token)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetReturnsTooShort_ForSevenCharacters()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string token = await CreateLinkAsync(user.UserId);

        // Act
        HttpResponseMessage response = await ResetAsync(_visitor, token, "1234567", "1234567");

        // Assert
        await ShouldBeErrorAsync(response, "Password.TooShort");
    }

    [Fact]
    public async Task ResetReturnsEmpty_ForBlankPassword()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string token = await CreateLinkAsync(user.UserId);

        // Act
        HttpResponseMessage response = await ResetAsync(_visitor, token, string.Empty, string.Empty);

        // Assert
        await ShouldBeErrorAsync(response, "Password.Empty");
    }

    [Fact]
    public async Task DeletingTheUserRemovesTheirLinks()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        await CreateLinkAsync(user.UserId);

        // Act
        HttpResponseMessage response = await _admin.DeleteAsync($"/users/{user.UserId}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        List<int> remaining = await fixture.SqlQueryAsync<int>(
            $"SELECT COUNT(*) AS Value FROM dbo.PasswordResetLinks WHERE UserId = {user.UserId}");
        remaining.Single().ShouldBe(0);
    }

    [Fact]
    public async Task StoresOnlyTheSha256HashOfTheToken()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();

        // Act
        string token = await CreateLinkAsync(user.UserId);

        // Assert
        List<byte[]> hashes = await fixture.SqlQueryAsync<byte[]>(
            $"SELECT TokenHash AS Value FROM dbo.PasswordResetLinks WHERE UserId = {user.UserId}");
        hashes.Single().ShouldBe(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    [Fact]
    public async Task LogsNoTokenWhileCreatingCheckingAndUsingALink()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        using CapturingLoggerProvider logs = new();
        WebApplicationFactory<Program> factory = fixture.Factory!.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Logging:LogLevel:Default", "Trace");
            builder.UseSetting("Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command", "Trace");
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
        });
        _disposables.Add(factory);
        using HttpClient visitor = factory.CreateClient();
        HttpResponseMessage created = await _admin.PostAsync(CreatePath(user.UserId), null, CancellationToken.None);
        string token = (await created.Content.ReadFromJsonAsync<CreatedPasswordResetLink>(CancellationToken.None))!.Token;
        string hashHex = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

        // Act
        (await CheckAsync(visitor, token)).EnsureSuccessStatusCode();
        (await ResetAsync(visitor, token, NewPassword, NewPassword)).EnsureSuccessStatusCode();

        // Assert
        logs.Messages.ShouldContain(m => m.Contains("Executed DbCommand", StringComparison.Ordinal));
        logs.Messages.ShouldAllBe(m => !m.Contains(token, StringComparison.Ordinal)
            && !m.Contains(hashHex, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task CheckReturnsTooManyRequests_OnThirtyFirstAttemptFromOneAddress()
    {
        // Arrange
        using HttpClient client = fixture.CreateOwnHostClientWithProductionLoginLimits();
        for (int i = 0; i < 30; i++)
        {
            await CheckAsync(client, "unknown", "10.0.2.1");
        }

        // Act
        HttpResponseMessage response = await CheckAsync(client, "unknown", "10.0.2.1");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task ResetReturnsTooManyRequests_OnThirtyFirstAttemptFromOneAddress()
    {
        // Arrange
        using HttpClient client = fixture.CreateOwnHostClientWithProductionLoginLimits();
        for (int i = 0; i < 30; i++)
        {
            await ResetAsync(client, "unknown", NewPassword, NewPassword, "10.0.2.2");
        }

        // Act
        HttpResponseMessage response = await ResetAsync(client, "unknown", NewPassword, NewPassword, "10.0.2.2");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    private static string CreatePath(int userId) => $"/users/{userId}/password-reset-link";

    private static async Task ShouldBeDeadLinkAsync(HttpResponseMessage response) =>
        await ShouldBeErrorAsync(response, ErrorCodes.UsersPasswordResetLinkDead);

    private static async Task ShouldBeErrorAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe(code);
    }

    private static async Task<HttpResponseMessage> CheckAsync(HttpClient client, string token, string? address = null) =>
        await SendAsync(client, CheckPath, new CheckPasswordResetLinkCommand(token), address);

    private static async Task<HttpResponseMessage> ResetAsync(
        HttpClient client, string token, string newPassword, string confirmNewPassword, string? address = null) =>
        await SendAsync(client, ResetPath, new ResetPasswordCommand(token, newPassword, confirmNewPassword), address);

    private static async Task<HttpResponseMessage> SendAsync<T>(HttpClient client, string path, T body, string? address)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(body),
        };

        if (address is not null)
        {
            request.Headers.Add("X-Forwarded-For", address);
        }

        return await client.SendAsync(request, CancellationToken.None);
    }

    private async Task<HttpResponseMessage> LoginAsync(string username, string password) =>
        await _visitor.PostAsJsonAsync("/users/login", new LoginCommand(username, password), CancellationToken.None);

    private async Task<string> CreateLinkAsync(int userId)
    {
        HttpResponseMessage response = await _admin.PostAsync(CreatePath(userId), null, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        CreatedPasswordResetLink? link = await response.Content.ReadFromJsonAsync<CreatedPasswordResetLink>(CancellationToken.None);
        return link!.Token;
    }

    private async Task<ClaimTestUser> CreateUserAsync()
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _disposables.Add(new DisposeAction(user.Client.Dispose));
        return user;
    }

    private HttpClient CreateClientWithClock(ManualTimeProvider clock)
    {
        WebApplicationFactory<Program> factory = fixture.Factory!.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        _disposables.Add(factory);

        HttpClient client = factory.CreateClient();
        _disposables.Add(new DisposeAction(client.Dispose));
        return client;
    }

    private sealed class DisposeAction(Action dispose) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public IReadOnlyCollection<string> Messages => _messages;

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(_messages);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                string values = state is IEnumerable<KeyValuePair<string, object?>> pairs
                    ? string.Join(' ', pairs.Select(p => $"{p.Key}={p.Value}"))
                    : string.Empty;
                messages.Enqueue($"{formatter(state, exception)} {values} {exception}");
            }
        }
    }
}
