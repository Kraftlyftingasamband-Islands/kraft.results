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
public sealed class GetAthleteClubHistoryTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/athletes";

    private readonly HttpClient _authorizedClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedClient = fixture.Factory!.CreateClient();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _clubSlugs = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        // Athletes first: their history keeps the clubs from being deleted.
        foreach (string slug in _athleteSlugs)
        {
            await _authorizedClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }

        foreach (string slug in _clubSlugs)
        {
            await _authorizedClient.DeleteAsync($"/teams/{slug}", CancellationToken.None);
        }

        _authorizedClient.Dispose();
        _unauthorizedClient.Dispose();
    }

    [Fact]
    public async Task ReturnsNotFound_WhenAthleteDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await _unauthorizedClient.GetAsync(
            $"{BasePath}/{Guid.NewGuid()}/clubhistory", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ReturnsEmptyList_WhenAthleteHasNoHistory()
    {
        // Arrange — POST /athletes requires a club, so only SQL gives an athlete no history
        string slug = await CreateAthleteAsync(TestSeedConstants.Club.Id);
        await fixture.ExecuteSqlAsync($"DELETE FROM ClubHistory WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {slug})");

        // Act
        HttpResponseMessage response = await _unauthorizedClient.GetAsync(
            $"{BasePath}/{slug}/clubhistory", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        List<AthleteClubHistoryEntry>? history = await response.Content
            .ReadFromJsonAsync<List<AthleteClubHistoryEntry>>(TestContext.Current.CancellationToken);
        history.ShouldNotBeNull();
        history.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReturnsCurrentClubWithoutEndYear_WhenAthleteHasOneEntry()
    {
        // Arrange
        string slug = await CreateAthleteAsync(TestSeedConstants.Club.Id);

        // Act
        List<AthleteClubHistoryEntry>? history = await _unauthorizedClient.GetFromJsonAsync<List<AthleteClubHistoryEntry>>(
            $"{BasePath}/{slug}/clubhistory", TestContext.Current.CancellationToken);

        // Assert
        history.ShouldNotBeNull();
        AthleteClubHistoryEntry entry = history.ShouldHaveSingleItem();
        entry.ShouldSatisfyAllConditions(
            () => entry.Club.ShouldBe(TestSeedConstants.Club.TitleFull),
            () => entry.ClubSlug.ShouldBe(TestSeedConstants.Club.Slug),
            () => entry.ClubShortTitle.ShouldBe(TestSeedConstants.Club.TitleShort),
            () => entry.ClubLogoImageFilename.ShouldBeNull(),
            () => entry.StartYear.ShouldBe(DateTime.UtcNow.Year),
            () => entry.EndYear.ShouldBeNull());
    }

    [Fact]
    public async Task ReturnsEntriesNewestFirst_EachEndingInTheYearOfTheDayBeforeTheNextStarts()
    {
        // Arrange — no endpoint records a past club yet, so the earlier entries are inserted directly
        int year = DateTime.UtcNow.Year;
        ClubSummary oldest = await CreateClubAsync();
        ClubSummary middle = await CreateClubAsync();
        ClubSummary previous = await CreateClubAsync();
        string slug = await CreateAthleteAsync(TestSeedConstants.Club.Id);
        await InsertEntryAsync(slug, oldest, new DateOnly(year - 7, 2, 14));
        await InsertEntryAsync(slug, middle, new DateOnly(year - 2, 2, 11));
        await InsertEntryAsync(slug, previous, new DateOnly(year - 1, 1, 1));

        // Act
        List<AthleteClubHistoryEntry>? history = await _unauthorizedClient.GetFromJsonAsync<List<AthleteClubHistoryEntry>>(
            $"{BasePath}/{slug}/clubhistory", TestContext.Current.CancellationToken);

        // Assert
        history.ShouldNotBeNull();
        history.Select(e => (e.ClubSlug, e.StartYear, e.EndYear)).ShouldBe(
        [
            (TestSeedConstants.Club.Slug, year, (int?)null),
            (previous.Slug, year - 1, year - 1),
            (middle.Slug, year - 2, year - 2),
            (oldest.Slug, year - 7, year - 2),
        ]);
    }

    [Fact]
    public async Task LeavesOutFutureEntry_AndKeepsCurrentClubOpen()
    {
        // Arrange — no endpoint records a future club yet, so the entry is inserted directly
        ClubSummary future = await CreateClubAsync();
        string slug = await CreateAthleteAsync(TestSeedConstants.Club.Id);
        await InsertEntryAsync(slug, future, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1));

        // Act
        List<AthleteClubHistoryEntry>? history = await _unauthorizedClient.GetFromJsonAsync<List<AthleteClubHistoryEntry>>(
            $"{BasePath}/{slug}/clubhistory", TestContext.Current.CancellationToken);

        // Assert
        history.ShouldNotBeNull();
        AthleteClubHistoryEntry entry = history.ShouldHaveSingleItem();
        entry.ShouldSatisfyAllConditions(
            () => entry.ClubSlug.ShouldBe(TestSeedConstants.Club.Slug),
            () => entry.EndYear.ShouldBeNull());
    }

    private async Task<string> CreateAthleteAsync(int clubId)
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithClubId(clubId)
            .Build();

        HttpResponseMessage response = await _authorizedClient.PostAsJsonAsync(
            BasePath, command, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{command.FirstName} {command.LastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<ClubSummary> CreateClubAsync()
    {
        CreateClubCommand command = new CreateClubCommandBuilder().Build();
        HttpResponseMessage response = await _authorizedClient.PostAsJsonAsync(
            "/teams", command, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        List<ClubSummary>? clubs = await _authorizedClient.GetFromJsonAsync<List<ClubSummary>>(
            "/teams", TestContext.Current.CancellationToken);
        ClubSummary club = clubs!.First(c => c.ShortTitle == command.TitleShort);
        _clubSlugs.Add(club.Slug);
        return club;
    }

    private async Task InsertEntryAsync(string athleteSlug, ClubSummary club, DateOnly startDate)
    {
        string date = startDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO ClubHistory (AthleteId, ClubId, StartDate, IsEstimated, HasBoardExemption)
            SELECT a.AthleteId, t.TeamId, {date}, 0, 0
            FROM Athletes a CROSS JOIN Teams t
            WHERE a.Slug = {athleteSlug} AND t.Slug = {club.Slug}
            """);
    }
}
