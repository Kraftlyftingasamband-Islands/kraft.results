using System.Globalization;
using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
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
    private static readonly DateOnly Joined = new(2020, 1, 1);
    private static readonly DateOnly March2022 = new(2022, 3, 1);
    private static readonly DateOnly October2022 = new(2022, 10, 1);

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();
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
        _nonAdminHttpClient.Dispose();
        _unauthorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task Create_AddsOneEntryForClubStartingFirstOfJanuaryThisYear_WhenNoStartDateIsGiven()
    {
        // Act
        string slug = await CreateAthleteAsync(clubStartDate: null);

        // Assert
        List<HistoryEntry> history = await GetHistoryAsync(slug);
        history.ShouldBe([new HistoryEntry(TestSeedConstants.Club.Id, new DateOnly(Today.Year, 1, 1), false, false)]);
    }

    [Fact]
    public async Task Create_StartsEntryOnGivenDate()
    {
        // Act
        string slug = await CreateAthleteAsync(clubStartDate: new DateOnly(2019, 5, 17));

        // Assert
        List<HistoryEntry> history = await GetHistoryAsync(slug);
        history.ShouldBe([new HistoryEntry(TestSeedConstants.Club.Id, new DateOnly(2019, 5, 17), false, false)]);
    }

    [Fact]
    public async Task Update_ChangesNoEntry()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        UpdateAthleteCommand command = new UpdateAthleteCommandBuilder().Build();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"{BasePath}/{slug}", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        string updatedSlug = Slug.Create($"{command.FirstName} {command.LastName}");
        _athleteSlugs.Add(updatedSlug);
        List<HistoryEntry> history = await GetHistoryAsync(updatedSlug);
        history.ShouldBe([new HistoryEntry(TestSeedConstants.Club.Id, Joined, false, false)]);
    }

    [Fact]
    public async Task Add_ReturnsCreated_AndRecordsEntryWithoutMarks()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int clubId = await CreateClubAsync();

        // Act
        HttpResponseMessage response = await AddAsync(slug, clubId, March2022);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        List<HistoryEntry> history = await GetHistoryAsync(slug);
        history.ShouldBe([
            new HistoryEntry(TestSeedConstants.Club.Id, Joined, false, false),
            new HistoryEntry(clubId, March2022, false, false),
        ]);
    }

    [Fact]
    public async Task Add_MakesNewClubTheCurrentClub_WhenItStartsToday()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        (int clubId, string title) = await CreateClubWithTitleAsync();

        // Act
        await AddAsync(slug, clubId, Today);

        // Assert
        AthleteEditDetails? details = await _authorizedHttpClient.GetFromJsonAsync<AthleteEditDetails>($"{BasePath}/{slug}/edit", CancellationToken.None);
        details.ShouldNotBeNull();
        details.Club.ShouldBe(title);
    }

    [Fact]
    public async Task Add_AcceptsFutureStartDate()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int clubId = await CreateClubAsync();
        DateOnly future = Today.AddYears(1);

        // Act
        HttpResponseMessage response = await AddAsync(slug, clubId, future);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await GetHistoryAsync(slug))[^1].ShouldBe(new HistoryEntry(clubId, future, false, false));
    }

    [Fact]
    public async Task Add_ReturnsConflict_WithOneSwitchPerYear_WhenSecondSwitchInYearHasNoExemption()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int firstClubId = await CreateClubAsync();
        int secondClubId = await CreateClubAsync();
        (await AddAsync(slug, firstClubId, March2022)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await AddAsync(slug, secondClubId, October2022);

        // Assert
        await ShouldBeConflictAsync(response, ErrorCodes.ClubHistoryOneSwitchPerYear);
        (await GetHistoryAsync(slug)).ShouldNotContain(e => e.ClubId == secondClubId);
    }

    [Fact]
    public async Task Add_RecordsEntryMarkedWithExemption_WhenSecondSwitchInYearHasExemption()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int firstClubId = await CreateClubAsync();
        int secondClubId = await CreateClubAsync();
        (await AddAsync(slug, firstClubId, March2022)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await AddAsync(slug, secondClubId, October2022, hasBoardExemption: true);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await GetHistoryAsync(slug))[^1].ShouldBe(new HistoryEntry(secondClubId, October2022, false, true));
    }

    [Fact]
    public async Task Add_StoresNoExemption_WhenNoneWasNeeded()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int clubId = await CreateClubAsync();

        // Act
        await AddAsync(slug, clubId, March2022, hasBoardExemption: true);

        // Assert
        (await GetHistoryAsync(slug))[^1].HasBoardExemption.ShouldBeFalse();
    }

    [Fact]
    public async Task Add_ReturnsConflict_WithDuplicateStartDate_WhenAnEntryStartsThatDay()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int clubId = await CreateClubAsync();

        // Act
        HttpResponseMessage response = await AddAsync(slug, clubId, Joined);

        // Assert
        await ShouldBeConflictAsync(response, ErrorCodes.ClubHistoryDuplicateStartDate);
    }

    [Fact]
    public async Task Add_ReturnsConflict_WithSameClubInARow_WhenClubIsTheCurrentClub()
    {
        // Arrange
        string slug = await CreateAthleteAsync();

        // Act
        HttpResponseMessage response = await AddAsync(slug, TestSeedConstants.Club.Id, March2022);

        // Assert
        await ShouldBeConflictAsync(response, ErrorCodes.ClubHistorySameClubInARow);
    }

    [Fact]
    public async Task Add_ReturnsBadRequest_WhenClubDoesNotExist()
    {
        // Arrange
        string slug = await CreateAthleteAsync();

        // Act
        HttpResponseMessage response = await AddAsync(slug, int.MaxValue, March2022);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Teams.ClubDoesNotExist");
    }

    [Fact]
    public async Task Add_ReturnsNotFound_WhenAthleteDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await AddAsync("no-such-athlete", TestSeedConstants.Club.Id, March2022);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Add_ReturnsForbidden_WhenUserIsNotAdmin()
    {
        // Arrange
        AddClubHistoryEntryCommand command = new(TestSeedConstants.Club.Id, March2022, false);

        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.PostAsJsonAsync($"{BasePath}/any/clubhistory", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Add_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Arrange
        AddClubHistoryEntryCommand command = new(TestSeedConstants.Club.Id, March2022, false);

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PostAsJsonAsync($"{BasePath}/any/clubhistory", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Correct_ReturnsOk_AndSetsClubAndDate()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int firstClubId = await CreateClubAsync();
        int secondClubId = await CreateClubAsync();
        await AddAsync(slug, firstClubId, March2022);
        int entryId = (await GetEntriesAsync(slug))[0].ClubHistoryEntryId;

        // Act
        HttpResponseMessage response = await CorrectAsync(slug, entryId, secondClubId, October2022);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetHistoryAsync(slug))[^1].ShouldBe(new HistoryEntry(secondClubId, October2022, false, false));
    }

    [Fact]
    public async Task Correct_ClearsEstimatedMark()
    {
        // Arrange — no endpoint marks an entry estimated; only the AddClubHistory migration did
        string slug = await CreateAthleteAsync();
        await fixture.ExecuteSqlAsync($"UPDATE ClubHistory SET IsEstimated = 1 WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {slug})");
        int entryId = (await GetEntriesAsync(slug)).Single().ClubHistoryEntryId;

        // Act
        await CorrectAsync(slug, entryId, TestSeedConstants.Club.Id, Joined.AddDays(14));

        // Assert
        (await GetHistoryAsync(slug)).ShouldBe([new HistoryEntry(TestSeedConstants.Club.Id, Joined.AddDays(14), false, false)]);
    }

    [Fact]
    public async Task Correct_IsNotRefusedByTheYearlyRule()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int firstClubId = await CreateClubAsync();
        int secondClubId = await CreateClubAsync();
        await AddAsync(slug, firstClubId, March2022);
        await AddAsync(slug, secondClubId, new DateOnly(2023, 5, 1));
        int laterEntryId = (await GetEntriesAsync(slug))[0].ClubHistoryEntryId;

        // Act
        HttpResponseMessage response = await CorrectAsync(slug, laterEntryId, secondClubId, October2022);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Correct_ReturnsConflict_WithSameClubInARow_WhenNeighbourHasTheClub()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int clubId = await CreateClubAsync();
        await AddAsync(slug, clubId, March2022);
        int entryId = (await GetEntriesAsync(slug))[0].ClubHistoryEntryId;

        // Act
        HttpResponseMessage response = await CorrectAsync(slug, entryId, TestSeedConstants.Club.Id, March2022);

        // Assert
        await ShouldBeConflictAsync(response, ErrorCodes.ClubHistorySameClubInARow);
    }

    [Fact]
    public async Task Correct_ReturnsConflict_WithDuplicateStartDate_WhenAnotherEntryStartsThatDay()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int clubId = await CreateClubAsync();
        await AddAsync(slug, clubId, March2022);
        int entryId = (await GetEntriesAsync(slug))[0].ClubHistoryEntryId;

        // Act
        HttpResponseMessage response = await CorrectAsync(slug, entryId, clubId, Joined);

        // Assert
        await ShouldBeConflictAsync(response, ErrorCodes.ClubHistoryDuplicateStartDate);
    }

    [Fact]
    public async Task Correct_ReturnsNotFound_WhenEntryBelongsToAnotherAthlete()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        string otherSlug = await CreateAthleteAsync();
        int otherEntryId = (await GetEntriesAsync(otherSlug)).Single().ClubHistoryEntryId;

        // Act
        HttpResponseMessage response = await CorrectAsync(slug, otherEntryId, TestSeedConstants.Club.Id, March2022);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Correct_ReturnsBadRequest_WhenClubDoesNotExist()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int entryId = (await GetEntriesAsync(slug)).Single().ClubHistoryEntryId;

        // Act
        HttpResponseMessage response = await CorrectAsync(slug, entryId, int.MaxValue, Joined);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Correct_ReturnsForbidden_WhenUserIsNotAdmin()
    {
        // Arrange
        CorrectClubHistoryEntryCommand command = new(TestSeedConstants.Club.Id, March2022);

        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.PutAsJsonAsync($"{BasePath}/any/clubhistory/1", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Correct_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Arrange
        CorrectClubHistoryEntryCommand command = new(TestSeedConstants.Club.Id, March2022);

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.PutAsJsonAsync($"{BasePath}/any/clubhistory/1", command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Remove_ReturnsNoContent_AndRemovesEntry()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int clubId = await CreateClubAsync();
        await AddAsync(slug, clubId, March2022);
        int entryId = (await GetEntriesAsync(slug))[0].ClubHistoryEntryId;

        // Act
        HttpResponseMessage response = await RemoveAsync(slug, entryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetHistoryAsync(slug)).ShouldBe([new HistoryEntry(TestSeedConstants.Club.Id, Joined, false, false)]);
    }

    [Fact]
    public async Task Remove_JoinsNeighboursOfTheSameClubIntoTheOlderOne()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int clubId = await CreateClubAsync();
        await AddAsync(slug, clubId, March2022);
        await AddAsync(slug, TestSeedConstants.Club.Id, new DateOnly(2023, 3, 1));
        int middleEntryId = (await GetEntriesAsync(slug))[1].ClubHistoryEntryId;

        // Act
        await RemoveAsync(slug, middleEntryId);

        // Assert
        (await GetHistoryAsync(slug)).ShouldBe([new HistoryEntry(TestSeedConstants.Club.Id, Joined, false, false)]);
    }

    [Fact]
    public async Task Remove_ReturnsConflict_WithOnlyEntry_WhenRemovingTheOnlyEntry()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int entryId = (await GetEntriesAsync(slug)).Single().ClubHistoryEntryId;

        // Act
        HttpResponseMessage response = await RemoveAsync(slug, entryId);

        // Assert
        await ShouldBeConflictAsync(response, ErrorCodes.ClubHistoryOnlyEntry);
        (await GetHistoryAsync(slug)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Remove_ReturnsNotFound_WhenEntryBelongsToAnotherAthlete()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        string otherSlug = await CreateAthleteAsync();
        int otherEntryId = (await GetEntriesAsync(otherSlug)).Single().ClubHistoryEntryId;

        // Act
        HttpResponseMessage response = await RemoveAsync(slug, otherEntryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Remove_ReturnsForbidden_WhenUserIsNotAdmin()
    {
        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.DeleteAsync($"{BasePath}/any/clubhistory/1", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Remove_ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.DeleteAsync($"{BasePath}/any/clubhistory/1", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Delete_RemovesClubHistory()
    {
        // Arrange
        string slug = await CreateAthleteAsync();
        int athleteId = (await fixture.SqlQueryAsync<int>($"SELECT AthleteId AS Value FROM Athletes WHERE Slug = {slug}")).Single();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        List<int> remaining = await fixture.SqlQueryAsync<int>($"SELECT ClubHistoryEntryId AS Value FROM ClubHistory WHERE AthleteId = {athleteId}");
        remaining.ShouldBeEmpty();
    }

    private static async Task ShouldBeConflictAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe(code);
    }

    private Task<string> CreateAthleteAsync() => CreateAthleteAsync(Joined);

    private async Task<string> CreateAthleteAsync(DateOnly? clubStartDate)
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithClubStartDate(clubStartDate)
            .Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(BasePath, command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{command.FirstName} {command.LastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> CreateClubAsync() => (await CreateClubWithTitleAsync()).ClubId;

    private async Task<(int ClubId, string Title)> CreateClubWithTitleAsync()
    {
        CreateClubCommand command = new CreateClubCommandBuilder().Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/teams", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        _clubSlugs.Add(Slug.Create(command.Title));
        return (int.Parse(response.Headers.Location!.ToString().TrimStart('/'), CultureInfo.InvariantCulture), command.TitleFull);
    }

    private Task<HttpResponseMessage> AddAsync(string slug, int clubId, DateOnly startDate, bool hasBoardExemption = false) =>
        _authorizedHttpClient.PostAsJsonAsync(
            $"{BasePath}/{slug}/clubhistory",
            new AddClubHistoryEntryCommand(clubId, startDate, hasBoardExemption),
            CancellationToken.None);

    private Task<HttpResponseMessage> CorrectAsync(string slug, int entryId, int clubId, DateOnly startDate) =>
        _authorizedHttpClient.PutAsJsonAsync(
            $"{BasePath}/{slug}/clubhistory/{entryId}",
            new CorrectClubHistoryEntryCommand(clubId, startDate),
            CancellationToken.None);

    private Task<HttpResponseMessage> RemoveAsync(string slug, int entryId) =>
        _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}/clubhistory/{entryId}", CancellationToken.None);

    private async Task<List<AthleteClubHistoryEntryDetails>> GetEntriesAsync(string slug)
    {
        List<AthleteClubHistoryEntryDetails>? entries = await _authorizedHttpClient.GetFromJsonAsync<List<AthleteClubHistoryEntryDetails>>(
            $"{BasePath}/{slug}/clubhistory/entries",
            CancellationToken.None);

        entries.ShouldNotBeNull();
        return entries;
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
