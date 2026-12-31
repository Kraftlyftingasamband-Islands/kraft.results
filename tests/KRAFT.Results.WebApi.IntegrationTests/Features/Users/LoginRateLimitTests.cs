using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[Collection(nameof(UsersCollection))]
public sealed class LoginRateLimitTests(CollectionFixture fixture)
{
    private const string Path = "/users/login";
    private const int AccountLimit = 5;
    private const int AddressLimit = 30;

    private readonly HttpClient _client = fixture.CreateOwnHostClientWithProductionLoginLimits();

    [Fact]
    public async Task ReturnsTooManyRequests_OnSixthAttemptForOneAccountFromOneAddress()
    {
        // Arrange
        string account = NewAccount();
        await AttemptAsync(account, "10.0.0.1", AccountLimit);

        // Act
        HttpResponseMessage response = await LoginAsync(account, "10.0.0.1");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task AllowsAnotherAccountFromSameAddress_WhenOneAccountIsLimited()
    {
        // Arrange
        string account = NewAccount();
        await AttemptAsync(account, "10.0.0.2", AccountLimit + 1);

        // Act
        HttpResponseMessage response = await LoginAsync(Constants.TestUser.Username, "10.0.0.2", Constants.TestUser.Password);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CountsAccountIgnoringLetterCaseAndSurroundingSpaces()
    {
        // Arrange
        string account = NewAccount();
        await AttemptAsync(account, "10.0.0.3", AccountLimit);

        // Act
        HttpResponseMessage response = await LoginAsync($"  {account.ToUpperInvariant()} ", "10.0.0.3");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task AllowsSameAccountFromAnotherAddress_WhenLimitedFromOneAddress()
    {
        // Arrange
        string account = NewAccount();
        await AttemptAsync(account, "10.0.0.4", AccountLimit + 1);

        // Act
        HttpResponseMessage response = await LoginAsync(account, "10.0.0.5");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsTooManyRequests_OnThirtyFirstAttemptFromOneAddressAcrossAccounts()
    {
        // Arrange
        await AttemptAcrossAccountsAsync("10.0.1.1", AddressLimit);

        // Act
        HttpResponseMessage response = await LoginAsync(NewAccount(), "10.0.1.1");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task AllowsAnotherAddress_WhenOneAddressIsLimited()
    {
        // Arrange
        await AttemptAcrossAccountsAsync("10.0.1.2", AddressLimit + 1);

        // Act
        HttpResponseMessage response = await LoginAsync(Constants.TestUser.Username, "10.0.1.3", Constants.TestUser.Password);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CountsConnectionAddress_WhenNoForwardedAddressIsSent()
    {
        // Arrange
        await AttemptAcrossAccountsAsync(address: null, AddressLimit);

        // Act
        HttpResponseMessage withoutHeader = await LoginAsync(NewAccount(), address: null);
        HttpResponseMessage withHeader = await LoginAsync(NewAccount(), "10.0.1.4");

        // Assert
        withoutHeader.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        withHeader.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static string NewAccount() => $"user{Guid.NewGuid():N}"[..20];

    private async Task AttemptAsync(string account, string address, int count)
    {
        for (int i = 0; i < count; i++)
        {
            await LoginAsync(account, address);
        }
    }

    private async Task AttemptAcrossAccountsAsync(string? address, int count)
    {
        for (int i = 0; i < count; i++)
        {
            await LoginAsync(NewAccount(), address);
        }
    }

    private async Task<HttpResponseMessage> LoginAsync(string account, string? address, string password = "wrong-password")
    {
        LoginCommand body = new LoginCommandBuilder()
            .WithUsername(account)
            .WithPassword(password)
            .Build();

        using HttpRequestMessage request = new(HttpMethod.Post, Path)
        {
            Content = JsonContent.Create(body),
        };

        if (address is not null)
        {
            request.Headers.Add("X-Forwarded-For", address);
        }

        return await _client.SendAsync(request, CancellationToken.None);
    }
}
