using System.Globalization;
using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.ClubHistory;

[Collection(nameof(UsersCollection))]
public sealed class ClubAdminAthleteClubHistoryTests(CollectionFixture fixture) : IAsyncDisposable
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly DateOnly Joined = new(2020, 1, 1);
    private static readonly DateOnly Switched = new(2022, 3, 1);

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly List<ClaimTestUser> _users = [];

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();

        foreach (ClaimTestUser user in _users)
        {
            user.Client.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Add_ReturnsConflictNamingAthleteAndClub_WhenSwitchingAwayToday()
    {
        // Arrange
        string clubTitle = $"Félag {Guid.NewGuid().ToString()[..8]}";
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin, title: clubTitle);
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (_, string slug) = await CreateClubAdminAthleteAsync(clubId);
        string name = await GetAthleteNameAsync(slug);

        // Act
        HttpResponseMessage response = await AddAsync(slug, otherClubId, Today);

        // Assert
        ErrorResponse error = await ShouldBeConflictAsync(response);
        error.Description.ShouldBe($"{name} er stjórnandi félagsins {clubTitle}. Taka þarf það hlutverk af áður en skipt er um félag.");
        (await GetEntriesAsync(slug)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Add_ReturnsConflict_WhenSwitchingAwayLater()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (_, string slug) = await CreateClubAdminAthleteAsync(clubId);

        // Act
        HttpResponseMessage response = await AddAsync(slug, otherClubId, Today.AddMonths(3));

        // Assert
        await ShouldBeConflictAsync(response);
        (await GetEntriesAsync(slug)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task AddPreview_ReturnsConflict_WhenSwitchingAway()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (_, string slug) = await CreateClubAdminAthleteAsync(clubId);

        // Act
        HttpResponseMessage response = await _admin.GetAsync(
            $"/athletes/{slug}/clubhistory/preview?clubId={otherClubId}&startDate={Iso(Today)}",
            CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response);
    }

    [Fact]
    public async Task Add_SavesOlderEntry_ThatKeepsAthleteInTheClub()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (_, string slug) = await CreateClubAdminAthleteAsync(clubId);

        // Act
        HttpResponseMessage response = await AddAsync(slug, otherClubId, Joined.AddYears(-2));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await GetEntriesAsync(slug)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Correct_SavesBackdatedEntry_ThatKeepsAthleteInTheClub()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (_, string slug) = await CreateClubAdminAthleteAsync(clubId);
        AthleteClubHistoryEntryDetails entry = (await GetEntriesAsync(slug)).Single();
        DateOnly backdated = Joined.AddYears(-1);

        // Act
        HttpResponseMessage response = await CorrectAsync(slug, entry.ClubHistoryEntryId, clubId, backdated);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetEntriesAsync(slug)).Single().StartDate.ShouldBe(backdated);
    }

    [Fact]
    public async Task Correct_ReturnsConflict_WhenChangingTheCurrentEntrysClub()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (_, string slug) = await CreateClubAdminAthleteAsync(clubId);
        AthleteClubHistoryEntryDetails entry = (await GetEntriesAsync(slug)).Single();

        // Act
        HttpResponseMessage response = await CorrectAsync(slug, entry.ClubHistoryEntryId, otherClubId, Joined);

        // Assert
        await ShouldBeConflictAsync(response);
        (await GetEntriesAsync(slug)).Single().ClubId.ShouldBe(clubId);
    }

    [Fact]
    public async Task Remove_ReturnsConflict_WhenAthleteWouldReturnToFormerClub()
    {
        // Arrange
        int formerClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: formerClubId, clubStartDate: Joined);
        (await AddAsync(slug, clubId, Switched)).EnsureSuccessStatusCode();
        await LinkAndAppointAsync(slug, clubId);
        AthleteClubHistoryEntryDetails current = (await GetEntriesAsync(slug)).Single(e => e.ClubId == clubId);

        // Act
        HttpResponseMessage response = await _admin.DeleteAsync(
            $"/athletes/{slug}/clubhistory/{current.ClubHistoryEntryId}", CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response);
        (await GetEntriesAsync(slug)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Add_SavesSwitch_AfterUserStepsDown()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser user, string slug) = await CreateClubAdminAthleteAsync(clubId);
        (await ClubAdminTestApi.ChangeAsync(_admin, user.UserId, null, confirmed: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await AddAsync(slug, otherClubId, Today);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await GetEntriesAsync(slug)).Count.ShouldBe(2);
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<ErrorResponse> ShouldBeConflictAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe(ErrorCodes.ClubHistoryAthleteIsClubAdmin);
        return error;
    }

    private async Task<(ClaimTestUser User, string Slug)> CreateClubAdminAthleteAsync(int clubId)
    {
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubId, clubStartDate: Joined);
        ClaimTestUser user = await LinkAndAppointAsync(slug, clubId);
        return (user, slug);
    }

    private async Task<ClaimTestUser> LinkAndAppointAsync(string slug, int clubId)
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(user);
        await AthleteClaimTestApi.LinkAsync(_admin, user, slug);
        await ClubAdminTestApi.AppointAsync(_admin, user.UserId, clubId);
        return user;
    }

    private async Task<string> GetAthleteNameAsync(string slug)
    {
        List<AthleteSummary>? athletes = await _admin.GetFromJsonAsync<List<AthleteSummary>>("/athletes", CancellationToken.None);
        return athletes!.Single(a => a.Slug == slug).Name;
    }

    private Task<HttpResponseMessage> AddAsync(string slug, int clubId, DateOnly startDate) =>
        AthleteClaimTestApi.AddClubHistoryEntryAsync(_admin, slug, clubId, startDate);

    private Task<HttpResponseMessage> CorrectAsync(string slug, int entryId, int clubId, DateOnly startDate) =>
        _admin.PutAsJsonAsync(
            $"/athletes/{slug}/clubhistory/{entryId}",
            new CorrectClubHistoryEntryCommand(clubId, startDate),
            CancellationToken.None);

    private async Task<List<AthleteClubHistoryEntryDetails>> GetEntriesAsync(string slug) =>
        (await _admin.GetFromJsonAsync<List<AthleteClubHistoryEntryDetails>>(
            $"/athletes/{slug}/clubhistory/entries",
            CancellationToken.None))!;
}
