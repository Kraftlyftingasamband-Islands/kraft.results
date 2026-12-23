using System.Net.Http.Json;

using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.TeamCompetition;

// A database of its own: these tests need a database where no club has team points.
[Collection(nameof(TeamCompetitionWithoutPointsCollection))]
public sealed class GetTeamCompetitionWithoutPointsTests(CollectionFixture fixture) : IDisposable
{
    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();

    public void Dispose() => _httpClient.Dispose();

    [Fact]
    public async Task DefaultSeason_IsTheCurrentYear_WhenNoYearHasTeamPoints()
    {
        // Arrange

        // Act
        TeamCompetitionResponse? response = await _httpClient.GetFromJsonAsync<TeamCompetitionResponse>("/team-competition", CancellationToken.None);

        // Assert
        response!.Year.ShouldBe(DateTime.UtcNow.Year);
    }

    [Fact]
    public async Task ListsNoYears_WhenNoYearHasTeamPoints()
    {
        // Arrange

        // Act
        TeamCompetitionYears? response = await _httpClient.GetFromJsonAsync<TeamCompetitionYears>("/team-competition/years", CancellationToken.None);

        // Assert
        response!.Years.ShouldBeEmpty();
    }
}
