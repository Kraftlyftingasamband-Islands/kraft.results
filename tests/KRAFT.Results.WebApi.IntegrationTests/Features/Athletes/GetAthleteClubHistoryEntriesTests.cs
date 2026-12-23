using System.Globalization;
using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;

[Collection(nameof(AthletesCollection))]
public sealed class GetAthleteClubHistoryEntriesTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/athletes";

    private static readonly DateOnly Joined = new(2020, 2, 14);

    private readonly HttpClient _authorizedClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedClient = fixture.Factory!.CreateClient();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _clubSlugs = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (string slug in _athleteSlugs)
        {
            await _authorizedClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }

        foreach (string slug in _clubSlugs)
        {
            await _authorizedClient.DeleteAsync($"/teams/{slug}", CancellationToken.None);
        }

        _authorizedClient.Dispose();
        _nonAdminClient.Dispose();
        _unauthorizedClient.Dispose();
    }

    [Fact]
    public async Task ReturnsEveryEntryNewestFirst_FutureIncluded_WithDatesAndMarks()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int switchedClubId = await CreateClubAsync();
        int exemptedClubId = await CreateClubAsync();
        int futureClubId = await CreateClubAsync();
        DateOnly future = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1);
        await AddAsync(slug, switchedClubId, new DateOnly(2022, 2, 11), false);
        await AddAsync(slug, exemptedClubId, new DateOnly(2022, 10, 22), true);
        await AddAsync(slug, futureClubId, future, false);

        // Act
        List<AthleteClubHistoryEntryDetails>? entries = await _authorizedClient.GetFromJsonAsync<List<AthleteClubHistoryEntryDetails>>(
            $"{BasePath}/{slug}/clubhistory/entries", TestContext.Current.CancellationToken);

        // Assert
        entries.ShouldNotBeNull();
        entries.Select(e => (e.ClubId, e.StartDate, e.IsEstimated, e.HasBoardExemption, e.StartYear, e.EndYear)).ShouldBe(
        [
            (futureClubId, future, false, false, future.Year, (int?)null),
            (exemptedClubId, new DateOnly(2022, 10, 22), false, true, 2022, future.AddDays(-1).Year),
            (switchedClubId, new DateOnly(2022, 2, 11), false, false, 2022, 2022),
            (TestSeedConstants.Club.Id, Joined, false, false, 2020, 2022),
        ]);
        entries.Select(e => e.ClubHistoryEntryId).Distinct().Count().ShouldBe(4);
    }

    [Fact]
    public async Task ReturnsClubDetails()
    {
        // Arrange
        string slug = await CreateAthleteAsync();

        // Act
        List<AthleteClubHistoryEntryDetails>? entries = await _authorizedClient.GetFromJsonAsync<List<AthleteClubHistoryEntryDetails>>(
            $"{BasePath}/{slug}/clubhistory/entries", TestContext.Current.CancellationToken);

        // Assert
        entries.ShouldNotBeNull();
        AthleteClubHistoryEntryDetails entry = entries.ShouldHaveSingleItem();
        entry.ShouldSatisfyAllConditions(
            () => entry.Club.ShouldBe(TestSeedConstants.Club.TitleFull),
            () => entry.ClubSlug.ShouldBe(TestSeedConstants.Club.Slug),
            () => entry.ClubShortTitle.ShouldBe(TestSeedConstants.Club.TitleShort),
            () => entry.ClubLogoImageFilename.ShouldBeNull());
    }

    [Fact]
    public async Task ReturnsNotFound_WhenAthleteDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await _authorizedClient.GetAsync(
            $"{BasePath}/{Guid.NewGuid()}/clubhistory/entries", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenUserIsNotAdmin()
    {
        // Act
        HttpResponseMessage response = await _nonAdminClient.GetAsync(
            $"{BasePath}/any/clubhistory/entries", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Act
        HttpResponseMessage response = await _unauthorizedClient.GetAsync(
            $"{BasePath}/any/clubhistory/entries", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<string> CreateAthleteAsync()
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithClubStartDate(Joined)
            .Build();
        HttpResponseMessage response = await _authorizedClient.PostAsJsonAsync(BasePath, command, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{command.FirstName} {command.LastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> CreateClubAsync()
    {
        CreateClubCommand command = new CreateClubCommandBuilder().Build();
        HttpResponseMessage response = await _authorizedClient.PostAsJsonAsync("/teams", command, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        _clubSlugs.Add(Slug.Create(command.Title));
        return int.Parse(response.Headers.Location!.ToString().TrimStart('/'), CultureInfo.InvariantCulture);
    }

    private async Task AddAsync(string slug, int clubId, DateOnly startDate, bool hasBoardExemption)
    {
        HttpResponseMessage response = await _authorizedClient.PostAsJsonAsync(
            $"{BasePath}/{slug}/clubhistory",
            new AddClubHistoryEntryCommand(clubId, startDate, hasBoardExemption),
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
    }
}
