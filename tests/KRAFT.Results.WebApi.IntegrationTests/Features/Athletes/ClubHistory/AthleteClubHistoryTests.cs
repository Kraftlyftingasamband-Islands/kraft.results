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

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.ClubHistory;

[Collection(nameof(AthletesCollection))]
public sealed class AthleteClubHistoryTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/athletes";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _clubSlugs = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (string slug in _athleteSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }

        foreach (string slug in _clubSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/teams/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task Create_AddsOneEntryForClubStartingFirstOfJanuaryThisYear()
    {
        // Act
        (string slug, _) = await CreateAthleteAsync();

        // Assert
        List<HistoryEntry> history = await GetHistoryAsync(slug);
        history.ShouldBe([new HistoryEntry(TestSeedConstants.Club.Id, new DateOnly(Today.Year, 1, 1), false, false)]);
    }

    [Fact]
    public async Task Update_RecordsOtherClubFromToday()
    {
        // Arrange
        (string slug, CreateAthleteCommand created) = await CreateAthleteAsync();
        int clubId = await CreateClubAsync();

        // Act
        HttpResponseMessage response = await UpdateClubAsync(slug, created, clubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        List<HistoryEntry> history = await GetHistoryAsync(slug);
        history[^1].ShouldBe(new HistoryEntry(clubId, Today, false, false));
    }

    [Fact]
    public async Task Update_MakesOtherClubTheCurrentClub()
    {
        // Arrange
        (string slug, CreateAthleteCommand created) = await CreateAthleteAsync();
        int clubId = await CreateClubAsync();

        // Act
        await UpdateClubAsync(slug, created, clubId);

        // Assert
        AthleteEditDetails? details = await _authorizedHttpClient.GetFromJsonAsync<AthleteEditDetails>($"{BasePath}/{slug}/edit", CancellationToken.None);
        details.ShouldNotBeNull();
        details.ClubId.ShouldBe(clubId);
    }

    [Fact]
    public async Task Update_ReplacesEntryStartingToday_WhenClubChangesTwiceInOneDay()
    {
        // Arrange
        (string slug, CreateAthleteCommand created) = await CreateAthleteAsync();
        int firstClubId = await CreateClubAsync();
        int secondClubId = await CreateClubAsync();
        await UpdateClubAsync(slug, created, firstClubId);

        // Act
        await UpdateClubAsync(slug, created, secondClubId);

        // Assert
        List<HistoryEntry> history = await GetHistoryAsync(slug);
        history.Where(e => e.StartDate == Today).ShouldHaveSingleItem().ClubId.ShouldBe(secondClubId);
        history.ShouldNotContain(e => e.ClubId == firstClubId);
    }

    [Fact]
    public async Task Update_ChangesNoEntry_WhenClubIsNull()
    {
        // Arrange
        (string slug, CreateAthleteCommand created) = await CreateAthleteAsync();

        // Act
        HttpResponseMessage response = await UpdateClubAsync(slug, created, null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        List<HistoryEntry> history = await GetHistoryAsync(slug);
        history.ShouldBe([new HistoryEntry(TestSeedConstants.Club.Id, new DateOnly(Today.Year, 1, 1), false, false)]);
    }

    [Fact]
    public async Task Update_ChangesNoEntry_WhenClubIsCurrentClub()
    {
        // Arrange
        (string slug, CreateAthleteCommand created) = await CreateAthleteAsync();

        // Act
        HttpResponseMessage response = await UpdateClubAsync(slug, created, TestSeedConstants.Club.Id);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        List<HistoryEntry> history = await GetHistoryAsync(slug);
        history.ShouldBe([new HistoryEntry(TestSeedConstants.Club.Id, new DateOnly(Today.Year, 1, 1), false, false)]);
    }

    [Fact]
    public async Task Delete_RemovesClubHistory()
    {
        // Arrange
        (string slug, _) = await CreateAthleteAsync();
        int athleteId = (await fixture.SqlQueryAsync<int>($"SELECT AthleteId AS Value FROM Athletes WHERE Slug = {slug}")).Single();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        List<int> remaining = await fixture.SqlQueryAsync<int>($"SELECT ClubHistoryEntryId AS Value FROM ClubHistory WHERE AthleteId = {athleteId}");
        remaining.ShouldBeEmpty();
    }

    private async Task<(string Slug, CreateAthleteCommand Command)> CreateAthleteAsync()
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder().Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(BasePath, command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{command.FirstName} {command.LastName}");
        _athleteSlugs.Add(slug);
        return (slug, command);
    }

    private async Task<int> CreateClubAsync()
    {
        CreateClubCommand command = new CreateClubCommandBuilder().Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/teams", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        _clubSlugs.Add(Slug.Create(command.Title));
        return int.Parse(response.Headers.Location!.ToString().TrimStart('/'), CultureInfo.InvariantCulture);
    }

    private Task<HttpResponseMessage> UpdateClubAsync(string slug, CreateAthleteCommand created, int? clubId)
    {
        UpdateAthleteCommand command = new UpdateAthleteCommandBuilder()
            .WithFirstName(created.FirstName)
            .WithLastName(created.LastName)
            .WithDateOfBirth(created.DateOfBirth)
            .WithClubId(clubId)
            .Build();

        return _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);
    }

    private async Task<List<HistoryEntry>> GetHistoryAsync(string slug)
    {
        List<string> rows = await fixture.SqlQueryAsync<string>(
            $"""
            SELECT CONCAT(e.ClubId, '|', CONVERT(char(10), e.StartDate, 23), '|', CAST(e.IsEstimated AS int), '|', CAST(e.HasBoardExemption AS int)) AS Value
            FROM ClubHistory e
            INNER JOIN Athletes a ON a.AthleteId = e.AthleteId
            WHERE a.Slug = {slug}
            """);

        return rows
            .Select(row => row.Split('|'))
            .Select(parts => new HistoryEntry(
                int.Parse(parts[0], CultureInfo.InvariantCulture),
                DateOnly.ParseExact(parts[1], "yyyy-MM-dd", CultureInfo.InvariantCulture),
                parts[2] == "1",
                parts[3] == "1"))
            .OrderBy(e => e.StartDate)
            .ToList();
    }

    private sealed record HistoryEntry(int ClubId, DateOnly StartDate, bool IsEstimated, bool HasBoardExemption);
}
