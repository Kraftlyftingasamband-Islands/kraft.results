using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[Collection(nameof(UsersCollection))]
public sealed class RegisterUserRateLimitTests(CollectionFixture fixture)
{
    private const string Path = "/users/register";
    private const int AddressLimit = 20;

    private readonly HttpClient _client = fixture.CreateOwnHostClientWithProductionRegisterLimit();

    [Fact]
    public async Task ReturnsTooManyRequests_OnTwentyFirstRegistrationFromOneAddress()
    {
        // Arrange
        await RegisterManyAsync("10.0.2.1", AddressLimit);

        // Act
        HttpResponseMessage response = await RegisterAsync("10.0.2.1");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task AllowsAnotherAddress_WhenOneAddressIsLimited()
    {
        // Arrange
        await RegisterManyAsync("10.0.2.2", AddressLimit + 1);

        // Act
        HttpResponseMessage response = await RegisterAsync("10.0.2.3");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task RegisterManyAsync(string address, int count)
    {
        for (int i = 0; i < count; i++)
        {
            await RegisterAsync(address);
        }
    }

    private async Task<HttpResponseMessage> RegisterAsync(string address)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, Path)
        {
            Content = JsonContent.Create(new RegisterUserCommandBuilder().Build()),
        };

        request.Headers.Add("X-Forwarded-For", address);

        return await _client.SendAsync(request, CancellationToken.None);
    }
}
