using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs;

[Collection(nameof(ClubsCollection))]
public sealed class GetClubOptionsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/teams/options";

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _clubSlugs = [];
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();

    [Fact]
    public async Task ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsOk()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deserializes()
    {
        // Arrange

        // Act
        IReadOnlyList<ClubOption>? response = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<ClubOption>>(Path, CancellationToken.None);

        // Assert
        response.ShouldNotBeNull();
    }

    [Fact]
    public async Task ReturnsTeamsWithIdAndTitle()
    {
        // Arrange

        // Act
        IReadOnlyList<ClubOption>? response = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<ClubOption>>(Path, CancellationToken.None);

        // Assert
        response!.ShouldContain(x => x.Id > 0 && !string.IsNullOrEmpty(x.Title));
    }

    [Fact]
    public async Task OrdersIcelandicClubsByTitleFirst()
    {
        // Arrange
        await CreateClubAsync("SWE");

        // Act
        IReadOnlyList<ClubOption>? response = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<ClubOption>>(Path, CancellationToken.None);

        // Assert
        List<string> icelandicTitles = await IcelandicTitlesAsync();
        response!.Select(x => x.Title).Take(icelandicTitles.Count).ToList().ShouldBe(icelandicTitles);
    }

    [Fact]
    public async Task OrdersForeignClubsByTitleAfterIcelandicClubs()
    {
        // Arrange
        string suffix = Guid.NewGuid().ToString("N");
        string laterTitle = $"B-{suffix}";
        string earlierTitle = $"A-{suffix}";
        await CreateClubAsync("SWE", laterTitle);
        await CreateClubAsync("NOR", earlierTitle);

        // Act
        IReadOnlyList<ClubOption>? response = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<ClubOption>>(Path, CancellationToken.None);

        // Assert
        int icelandicCount = (await IcelandicTitlesAsync()).Count;
        List<string> foreignTitles = response!.Skip(icelandicCount).Select(x => x.Title).ToList();
        foreignTitles.IndexOf(earlierTitle).ShouldBeGreaterThanOrEqualTo(0);
        foreignTitles.IndexOf(earlierTitle).ShouldBeLessThan(foreignTitles.IndexOf(laterTitle));
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (string slug in _clubSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/teams/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _unauthorizedHttpClient.Dispose();
    }

    private async Task<List<string>> IcelandicTitlesAsync()
    {
        IReadOnlyList<ClubSummary>? clubs = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<ClubSummary>>("/teams", CancellationToken.None);
        return clubs!.Select(x => x.Title).ToList();
    }

    private async Task CreateClubAsync(string countryCode, string? title = null)
    {
        CreateClubCommandBuilder builder = new CreateClubCommandBuilder().WithCountryCode(countryCode);
        CreateClubCommand command = (title is null ? builder : builder.WithTitle(title)).Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/teams", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        _clubSlugs.Add(Slug.Create(command.Title));
    }
}
