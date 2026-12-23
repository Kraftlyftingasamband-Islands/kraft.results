using System.Globalization;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs;

[Collection(nameof(ClubsCollection))]
public sealed class ClubMembersFromClubHistoryTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/teams";

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _clubSlugs = [];
    private string _formerClubSlug = string.Empty;
    private string _currentClubSlug = string.Empty;
    private string _athleteSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_formerClubSlug, int formerClubId) = await CreateClubAsync();
        (_currentClubSlug, int currentClubId) = await CreateClubAsync();

        CreateAthleteCommand created = new CreateAthleteCommandBuilder()
            .WithClubId(formerClubId)
            .Build();
        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync("/athletes", created, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();
        _athleteSlug = Slug.Create($"{created.FirstName} {created.LastName}");
        _athleteSlugs.Add(_athleteSlug);

        UpdateAthleteCommand update = new UpdateAthleteCommandBuilder()
            .WithFirstName(created.FirstName)
            .WithLastName(created.LastName)
            .WithDateOfBirth(created.DateOfBirth)
            .WithClubId(currentClubId)
            .Build();
        HttpResponseMessage updateResponse = await _authorizedHttpClient.PutAsJsonAsync($"/athletes/{_athleteSlug}", update, CancellationToken.None);
        updateResponse.EnsureSuccessStatusCode();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (string slug in _athleteSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        foreach (string slug in _clubSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task ListsAthleteAmongMembersOfCurrentClub()
    {
        // Act
        ClubDetails? details = await _authorizedHttpClient.GetFromJsonAsync<ClubDetails>($"{BasePath}/{_currentClubSlug}", CancellationToken.None);

        // Assert
        details.ShouldNotBeNull();
        details.Members.ShouldContain(m => m.Slug == _athleteSlug);
    }

    [Fact]
    public async Task LeavesAthleteOutOfMembersOfFormerClub()
    {
        // Act
        ClubDetails? details = await _authorizedHttpClient.GetFromJsonAsync<ClubDetails>($"{BasePath}/{_formerClubSlug}", CancellationToken.None);

        // Assert
        details.ShouldNotBeNull();
        details.Members.ShouldNotContain(m => m.Slug == _athleteSlug);
    }

    private async Task<(string Slug, int ClubId)> CreateClubAsync()
    {
        CreateClubCommand command = new CreateClubCommandBuilder().Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(BasePath, command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create(command.Title);
        _clubSlugs.Add(slug);
        return (slug, int.Parse(response.Headers.Location!.ToString().TrimStart('/'), CultureInfo.InvariantCulture));
    }
}
