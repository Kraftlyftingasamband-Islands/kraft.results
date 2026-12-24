using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[Collection(nameof(UsersCollection))]
public sealed class GetUserEditDetailsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/users";

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();
    private readonly List<ClaimTestUser> _users = [];

    private int _userId;
    private string _email = string.Empty;

    public async ValueTask InitializeAsync()
    {
        CreateUserCommand createCommand = new CreateUserCommandBuilder().Build();
        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(BasePath, createCommand, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();
        _email = createCommand.Email;
        List<UserSummary>? users = await _authorizedHttpClient.GetFromJsonAsync<List<UserSummary>>(BasePath, CancellationToken.None);
        _userId = users!.First(u => u.Email == _email).UserId;
        ChangeUserRoleCommand roleCommand = new(["Admin"]);
        await _authorizedHttpClient.PatchAsJsonAsync($"{BasePath}/{_userId}/role", roleCommand, CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        if (_userId != 0)
        {
            try
            {
                await _authorizedHttpClient.DeleteAsync($"{BasePath}/{_userId}?confirmed=true", CancellationToken.None);
            }
            catch (HttpRequestException)
            {
                // Best-effort cleanup; do not mask test failures.
            }
        }

        _authorizedHttpClient.Dispose();
        _nonAdminHttpClient.Dispose();
        _unauthorizedHttpClient.Dispose();

        foreach (ClaimTestUser user in _users)
        {
            user.Client.Dispose();
        }
    }

    [Fact]
    public async Task ReturnsOk_WithUserDetails_WhenUserExists()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.GetAsync(
            $"{BasePath}/{_userId}/edit", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        UserEditDetails? details = await response.Content.ReadFromJsonAsync<UserEditDetails>(CancellationToken.None);
        details.ShouldNotBeNull();
        details.Email.ShouldBe(_email);
        details.Roles.ShouldContain("Admin");
    }

    [Fact]
    public async Task ReturnsNoClubAdminClub_WhenUserIsNotClubAdmin()
    {
        // Act
        UserEditDetails? details = await _authorizedHttpClient.GetFromJsonAsync<UserEditDetails>(
            $"{BasePath}/{_userId}/edit", CancellationToken.None);

        // Assert
        details.ShouldNotBeNull();
        details.ClubAdminClubId.ShouldBeNull();
    }

    [Fact]
    public async Task ReturnsActiveClubAdminClub_WhenUserIsClubAdmin()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_authorizedHttpClient);
        await ClubAdminTestApi.AppointAsync(_authorizedHttpClient, _userId, clubId);

        // Act
        UserEditDetails? details = await _authorizedHttpClient.GetFromJsonAsync<UserEditDetails>(
            $"{BasePath}/{_userId}/edit", CancellationToken.None);

        // Assert
        details.ShouldNotBeNull();
        details.ClubAdminClubId.ShouldBe(clubId);
    }

    [Fact]
    public async Task ReturnsNoLinkedAthlete_WhenUserHasNoAthlete()
    {
        // Act
        UserEditDetails? details = await _authorizedHttpClient.GetFromJsonAsync<UserEditDetails>(
            $"{BasePath}/{_userId}/edit", CancellationToken.None);

        // Assert
        details!.LinkedAthleteName.ShouldBeNull();
        details.LinkedAthleteClubId.ShouldBeNull();
        details.LinkedAthleteNextSwitch.ShouldBeNull();
    }

    [Fact]
    public async Task ReturnsLinkedAthletesClub_WhenAthleteStaysInIt()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_authorizedHttpClient);
        (ClaimTestUser user, string slug) = await CreateLinkedUserAsync(clubId);

        // Act
        UserEditDetails? details = await _authorizedHttpClient.GetFromJsonAsync<UserEditDetails>(
            $"{BasePath}/{user.UserId}/edit", CancellationToken.None);

        // Assert
        details!.LinkedAthleteName.ShouldBe(await GetAthleteNameAsync(slug));
        details.LinkedAthleteClubId.ShouldBe(clubId);
        details.LinkedAthleteNextSwitch.ShouldBeNull();
    }

    [Fact]
    public async Task ReturnsNextSwitchAndNoClub_WhenLinkedAthleteSwitchesClubLater()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_authorizedHttpClient);
        int nextClubId = await ClubAdminTestApi.CreateClubAsync(_authorizedHttpClient);
        (ClaimTestUser user, string slug) = await CreateLinkedUserAsync(clubId);
        DateOnly later = DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(2);
        (await AthleteClaimTestApi.AddClubHistoryEntryAsync(_authorizedHttpClient, slug, nextClubId, later)).EnsureSuccessStatusCode();

        // Act
        UserEditDetails? details = await _authorizedHttpClient.GetFromJsonAsync<UserEditDetails>(
            $"{BasePath}/{user.UserId}/edit", CancellationToken.None);

        // Assert
        details!.LinkedAthleteName.ShouldNotBeNull();
        details.LinkedAthleteClubId.ShouldBeNull();
        details.LinkedAthleteNextSwitch.ShouldBe(later);
    }

    [Fact]
    public async Task ReturnsNoClub_WhenLinkedAthleteHasNoClubToday()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_authorizedHttpClient);
        (ClaimTestUser user, string slug) = await CreateLinkedUserAsync(clubId);
        int athleteId = await AthleteClaimTestApi.GetAthleteIdAsync(fixture, slug);
        await fixture.ExecuteSqlAsync($"DELETE FROM ClubHistory WHERE AthleteId = {athleteId}");

        // Act
        UserEditDetails? details = await _authorizedHttpClient.GetFromJsonAsync<UserEditDetails>(
            $"{BasePath}/{user.UserId}/edit", CancellationToken.None);

        // Assert
        details!.LinkedAthleteName.ShouldNotBeNull();
        details.LinkedAthleteClubId.ShouldBeNull();
        details.LinkedAthleteNextSwitch.ShouldBeNull();
    }

    [Fact]
    public async Task ListsOnlyIcelandicClubs_OrderedByTitle()
    {
        // Arrange
        string prefix = Guid.NewGuid().ToString("N")[..8];
        int laterClubId = await ClubAdminTestApi.CreateClubAsync(_authorizedHttpClient, title: $"{prefix} B");
        int earlierClubId = await ClubAdminTestApi.CreateClubAsync(_authorizedHttpClient, title: $"{prefix} A");
        int foreignClubId = await ClubAdminTestApi.CreateClubAsync(_authorizedHttpClient, countryCode: "NOR", title: $"{prefix} C");

        // Act
        UserEditDetails? details = await _authorizedHttpClient.GetFromJsonAsync<UserEditDetails>(
            $"{BasePath}/{_userId}/edit", CancellationToken.None);

        // Assert
        details.ShouldNotBeNull();
        details.IcelandicClubs.Where(c => c.Title.StartsWith(prefix, StringComparison.Ordinal)).Select(c => c.Id)
            .ShouldBe([earlierClubId, laterClubId]);
        details.IcelandicClubs.ShouldNotContain(c => c.Id == foreignClubId);
    }

    [Fact]
    public async Task ReturnsNotFound_WhenUserDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await _authorizedHttpClient.GetAsync(
            $"{BasePath}/{int.MaxValue}/edit", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenUserIsNotAdmin()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.GetAsync(
            $"{BasePath}/{_userId}/edit", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.GetAsync(
            $"{BasePath}/1/edit", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<(ClaimTestUser User, string Slug)> CreateLinkedUserAsync(int clubId)
    {
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_authorizedHttpClient, clubId: clubId, clubStartDate: new DateOnly(2020, 1, 1));
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _authorizedHttpClient);
        _users.Add(user);
        await AthleteClaimTestApi.LinkAsync(_authorizedHttpClient, user, slug);
        return (user, slug);
    }

    private async Task<string> GetAthleteNameAsync(string slug)
    {
        List<AthleteSummary>? athletes = await _authorizedHttpClient.GetFromJsonAsync<List<AthleteSummary>>("/athletes", CancellationToken.None);
        return athletes!.Single(a => a.Slug == slug).Name;
    }
}
