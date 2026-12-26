using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Features.Users.Infrastructure;
using KRAFT.Results.WebApi.Features.Users.RenewToken;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[Collection(nameof(UsersCollection))]
public sealed class RenewTokenTests(CollectionFixture fixture) : IAsyncDisposable
{
    private const string Path = "/users/renew";

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly List<IAsyncDisposable> _disposables = [];

    public async ValueTask DisposeAsync()
    {
        foreach (IAsyncDisposable disposable in Enumerable.Reverse(_disposables))
        {
            await disposable.DisposeAsync();
        }

        _admin.Dispose();
    }

    [Fact]
    public async Task ReturnsUnauthorized_ForVisitor()
    {
        // Arrange
        using HttpClient visitor = fixture.Factory!.CreateClient();

        // Act
        HttpResponseMessage response = await visitor.PostAsync(Path, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsNewTokenWithTheLoginTime_WhenSignedIn()
    {
        // Arrange
        ClaimTestUser user = await CreateSignedInUserAsync();
        JsonWebToken current = CurrentToken(user.Client);

        // Act
        HttpResponseMessage response = await user.Client.PostAsync(Path, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        JsonWebToken renewed = await ReadTokenAsync(response);
        renewed.GetClaim(JwtRegisteredClaimNames.AuthTime).Value.ShouldBe(current.GetClaim(JwtRegisteredClaimNames.AuthTime).Value);
        renewed.Subject.ShouldBe(user.UserId.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task ReturnsTokenValidForSixtyMinutesFromRenewal()
    {
        // Arrange
        ClaimTestUser user = await CreateSignedInUserAsync();
        ManualTimeProvider clock = new();
        clock.Advance(TimeSpan.FromMinutes(55));
        HttpClient later = CreateClientWithClock(clock, user.Client);

        // Act
        HttpResponseMessage response = await later.PostAsync(Path, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        JsonWebToken renewed = await ReadTokenAsync(response);
        renewed.ValidTo.ShouldBe(clock.GetUtcNow().UtcDateTime.AddMinutes(60), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task ReturnsNewToken_JustBeforeTwelveHoursAfterLogin()
    {
        // Arrange
        ClaimTestUser user = await CreateSignedInUserAsync();
        ManualTimeProvider clock = new();
        clock.Advance(RenewTokenHandler.LoginLifetime - TimeSpan.FromMinutes(1));
        HttpClient later = CreateClientWithClock(clock, user.Client);

        // Act
        HttpResponseMessage response = await later.PostAsync(Path, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ReturnsUnauthorized_TwelveHoursAfterLogin()
    {
        // Arrange
        ClaimTestUser user = await CreateSignedInUserAsync();
        ManualTimeProvider clock = new();
        clock.Advance(RenewTokenHandler.LoginLifetime);
        HttpClient later = CreateClientWithClock(clock, user.Client);

        // Act
        HttpResponseMessage response = await later.PostAsync(Path, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenTheUserWasDeleted()
    {
        // Arrange
        ClaimTestUser user = await CreateSignedInUserAsync();
        (await _admin.DeleteAsync($"/users/{user.UserId}", CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await user.Client.PostAsync(Path, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenThePasswordChangedSinceLogin()
    {
        // Arrange
        ClaimTestUser user = await CreateSignedInUserAsync();
        ManualTimeProvider clock = new();
        clock.Advance(TimeSpan.FromSeconds(2));
        HttpClient later = CreateClientWithClock(clock, user.Client);
        const string newPassword = "AnotherSecurePassword123";
        (await later.PostAsJsonAsync(
            "/users/change-password",
            new ChangePasswordCommand(user.Command.Password, newPassword, newPassword),
            CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await later.PostAsync(Path, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenThePasswordWasResetSinceLogin()
    {
        // Arrange
        ClaimTestUser user = await CreateSignedInUserAsync();
        ManualTimeProvider clock = new();
        clock.Advance(TimeSpan.FromSeconds(2));
        HttpClient later = CreateClientWithClock(clock, user.Client);
        HttpResponseMessage created = await _admin.PostAsync($"/users/{user.UserId}/password-reset-link", null, CancellationToken.None);
        created.EnsureSuccessStatusCode();
        string token = (await created.Content.ReadFromJsonAsync<CreatedPasswordResetLink>(CancellationToken.None))!.Token;
        const string newPassword = "AnotherSecurePassword123";
        (await later.PostAsJsonAsync(
            "/users/password-reset",
            new ResetPasswordCommand(token, newPassword, newPassword),
            CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await later.PostAsync(Path, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsNewToken_WhenLoggedInAgainAfterThePasswordChanged()
    {
        // Arrange
        ClaimTestUser user = await CreateSignedInUserAsync();
        const string newPassword = "AnotherSecurePassword123";
        (await user.Client.PostAsJsonAsync(
            "/users/change-password",
            new ChangePasswordCommand(user.Command.Password, newPassword, newPassword),
            CancellationToken.None)).EnsureSuccessStatusCode();
        ManualTimeProvider clock = new();
        clock.Advance(TimeSpan.FromSeconds(2));
        HttpClient later = CreateClientWithClock(clock, user.Client);
        HttpResponseMessage login = await later.PostAsJsonAsync(
            "/users/login", new LoginCommand(user.Command.UserName, newPassword), CancellationToken.None);
        login.EnsureSuccessStatusCode();
        later.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", (await login.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None))!.AccessToken);

        // Act
        HttpResponseMessage response = await later.PostAsync(Path, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ReturnsUnauthorized_ForTokenWithoutLoginTime()
    {
        // Arrange
        ClaimTestUser user = await CreateSignedInUserAsync();
        using HttpClient client = fixture.Factory!.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateTokenWithoutLoginTime(user.UserId));

        // Act
        HttpResponseMessage response = await client.PostAsync(Path, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsTokenWithTheRolesInTheDatabase_WhenTheRoleChangedSinceLogin()
    {
        // Arrange
        ClaimTestUser user = await CreateSignedInUserAsync();
        CurrentToken(user.Client).Claims.ShouldNotContain(c => c.Type == ClaimTypes.Role);
        (await _admin.PatchAsJsonAsync($"/users/{user.UserId}/role", new ChangeUserRoleCommand(["Admin"]), CancellationToken.None))
            .EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await user.Client.PostAsync(Path, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        JsonWebToken renewed = await ReadTokenAsync(response);
        renewed.Claims.Where(c => c.Type == ClaimTypes.Role).Select(c => c.Value).ShouldBe(["Admin"]);
    }

    private static JsonWebToken CurrentToken(HttpClient client) =>
        new(client.DefaultRequestHeaders.Authorization!.Parameter!);

    private static async Task<JsonWebToken> ReadTokenAsync(HttpResponseMessage response)
    {
        AuthenticatedResponse? body = await response.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
        return new JsonWebToken(body!.AccessToken);
    }

    // A token as issued before the login time was written into it.
    private string CreateTokenWithoutLoginTime(int userId)
    {
        JwtOptions options = fixture.Factory!.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        SecurityTokenDescriptor descriptor = new()
        {
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, userId.ToString(CultureInfo.InvariantCulture))]),
            Expires = DateTime.UtcNow.AddMinutes(options.ExpirationInMinutes),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key)), SecurityAlgorithms.HmacSha256),
            Issuer = options.Issuer,
            Audience = options.Audience,
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private async Task<ClaimTestUser> CreateSignedInUserAsync()
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _disposables.Add(new DisposeAction(user.Client.Dispose));
        return user;
    }

    private HttpClient CreateClientWithClock(ManualTimeProvider clock, HttpClient signedIn)
    {
        WebApplicationFactory<Program> factory = fixture.Factory!.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        _disposables.Add(factory);

        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = signedIn.DefaultRequestHeaders.Authorization;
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
}
