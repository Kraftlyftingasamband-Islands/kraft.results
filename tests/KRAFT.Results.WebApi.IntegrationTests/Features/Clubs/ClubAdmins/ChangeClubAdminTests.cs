using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

[Collection(nameof(UsersCollection))]
public sealed class ChangeClubAdminTests(CollectionFixture fixture) : IAsyncDisposable
{
    // https://learn.microsoft.com/sql/relational-databases/errors-events/database-engine-events-and-errors-2000-to-2999
    private const int DuplicateKeyInUniqueIndexErrorNumber = 2601;

    private readonly HttpClient _client = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _anonymousClient = fixture.Factory!.CreateClient();
    private readonly List<ClaimTestUser> _users = [];

    public ValueTask DisposeAsync()
    {
        _client.Dispose();
        _nonAdminClient.Dispose();
        _anonymousClient.Dispose();

        foreach (ClaimTestUser user in _users)
        {
            user.Client.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task AppointsUser_WhenClubIsIcelandic()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_client);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, userId, clubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_client, userId)).ShouldBe(clubId);
    }

    [Fact]
    public async Task RecordsWhoAppointedAndWhen_WhenAppointing()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (int userId, CreateUserCommand user) = await ClubAdminTestApi.CreateUserAsync(_client);
        DateTime before = DateTime.UtcNow.AddSeconds(-1);

        // Act
        await ClubAdminTestApi.AppointAsync(_client, userId, clubId);

        // Assert
        ClubAdmin record = (await GetRecordsAsync(userId)).ShouldHaveSingleItem();
        record.Username.ShouldBe(user.UserName);
        record.ClubId.ShouldBe(clubId);
        record.AppointedBy.ShouldBe(Constants.TestUser.Username);
        record.AppointedOn.ShouldBeGreaterThan(before);
        record.EndedOn.ShouldBeNull();
        record.EndedBy.ShouldBeNull();
    }

    [Fact]
    public async Task AllowsManyAdminsOfOneClub()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (int firstUserId, _) = await ClubAdminTestApi.CreateUserAsync(_client);
        (int secondUserId, _) = await ClubAdminTestApi.CreateUserAsync(_client);
        await ClubAdminTestApi.AppointAsync(_client, firstUserId, clubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, secondUserId, clubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_client, firstUserId)).ShouldBe(clubId);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_client, secondUserId)).ShouldBe(clubId);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenClubIsNotIcelandic()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client, countryCode: "NOR");
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_client);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, userId, clubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadErrorCodeAsync(response)).ShouldBe("ClubAdmins.ClubNotIcelandic");
        (await GetRecordsAsync(userId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ReturnsNotFound_WhenUserDoesNotExist()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, int.MaxValue, clubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ReadErrorCodeAsync(response)).ShouldBe("Users.NotFound");
    }

    [Fact]
    public async Task ReturnsNotFound_WhenClubDoesNotExist()
    {
        // Arrange
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_client);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, userId, int.MaxValue);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ReadErrorCodeAsync(response)).ShouldBe("Teams.NotFound");
    }

    [Fact]
    public async Task ChangesNothing_WhenClubIsTheActiveOne()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_client);
        await ClubAdminTestApi.AppointAsync(_client, userId, clubId);
        ClubAdmin before = (await GetRecordsAsync(userId)).ShouldHaveSingleItem();

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, userId, clubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        ClubAdmin after = (await GetRecordsAsync(userId)).ShouldHaveSingleItem();
        after.ClubAdminId.ShouldBe(before.ClubAdminId);
        after.EndedOn.ShouldBeNull();
    }

    [Fact]
    public async Task ChangesNothing_WhenRemovingFromUserWithoutClub()
    {
        // Arrange
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_client);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, userId, null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetRecordsAsync(userId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ReturnsConflict_WhenRemovingLastAdminUnconfirmed()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_client);
        await ClubAdminTestApi.AppointAsync(_client, userId, clubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, userId, null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe("ClubAdmins.LastClubAdmin");
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_client, userId)).ShouldBe(clubId);
    }

    [Fact]
    public async Task EndsRecordWithoutDeletingIt_WhenRemovingLastAdminConfirmed()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_client);
        await ClubAdminTestApi.AppointAsync(_client, userId, clubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, userId, null, confirmed: true);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_client, userId)).ShouldBeNull();
        ClubAdmin record = (await GetRecordsAsync(userId)).ShouldHaveSingleItem();
        record.EndedOn.ShouldNotBeNull();
        record.EndedBy.ShouldBe(Constants.TestUser.Username);
        record.AppointedBy.ShouldBe(Constants.TestUser.Username);
    }

    [Fact]
    public async Task RemovesWithoutConfirmation_WhenClubHasAnotherAdmin()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_client);
        (int otherUserId, _) = await ClubAdminTestApi.CreateUserAsync(_client);
        await ClubAdminTestApi.AppointAsync(_client, userId, clubId);
        await ClubAdminTestApi.AppointAsync(_client, otherUserId, clubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, userId, null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_client, userId)).ShouldBeNull();
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_client, otherUserId)).ShouldBe(clubId);
    }

    [Fact]
    public async Task ReturnsConflict_WhenMovingLastAdminUnconfirmed()
    {
        // Arrange
        int oldClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        int newClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_client);
        await ClubAdminTestApi.AppointAsync(_client, userId, oldClubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, userId, newClubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe("ClubAdmins.LastClubAdmin");
        (await GetRecordsAsync(userId)).ShouldHaveSingleItem().ClubId.ShouldBe(oldClubId);
    }

    [Fact]
    public async Task EndsOldRecordAndStartsNewOne_WhenMovingConfirmed()
    {
        // Arrange
        int oldClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        int newClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_client);
        await ClubAdminTestApi.AppointAsync(_client, userId, oldClubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, userId, newClubId, confirmed: true);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        List<ClubAdmin> records = await GetRecordsAsync(userId);
        records.Count.ShouldBe(2);
        ClubAdmin ended = records.Single(r => r.ClubId == oldClubId);
        ended.EndedOn.ShouldNotBeNull();
        ended.EndedBy.ShouldBe(Constants.TestUser.Username);
        records.Single(r => r.ClubId == newClubId).EndedOn.ShouldBeNull();
    }

    [Fact]
    public async Task MovesWithoutConfirmation_WhenOldClubHasAnotherAdmin()
    {
        // Arrange
        int oldClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        int newClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_client);
        (int otherUserId, _) = await ClubAdminTestApi.CreateUserAsync(_client);
        await ClubAdminTestApi.AppointAsync(_client, userId, oldClubId);
        await ClubAdminTestApi.AppointAsync(_client, otherUserId, oldClubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, userId, newClubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_client, userId)).ShouldBe(newClubId);
    }

    [Fact]
    public async Task AppointsCaller_WhenGlobalAdminAppointsThemselves()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        int selfUserId = await ClubAdminTestApi.GetSeededUserIdAsync(_client);

        try
        {
            // Act
            HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, selfUserId, clubId);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await ClubAdminTestApi.GetClubAdminClubIdAsync(_client, selfUserId)).ShouldBe(clubId);
        }
        finally
        {
            await ClubAdminTestApi.ChangeAsync(_client, selfUserId, null, confirmed: true);
        }
    }

    [Fact]
    public async Task DatabaseRefusesSecondActiveRecord_ForOneUser()
    {
        // Arrange
        int firstClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        int secondClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (int userId, _) = await ClubAdminTestApi.CreateUserAsync(_client);
        await ClubAdminTestApi.AppointAsync(_client, userId, firstClubId);

        // Act
        SqlException exception = await Should.ThrowAsync<SqlException>(() => fixture.ExecuteSqlAsync(
            $"INSERT INTO ClubAdmins (UserId, Username, ClubId, AppointedOn, AppointedBy) VALUES ({userId}, 'x', {secondClubId}, SYSUTCDATETIME(), 'x')"));

        // Assert
        exception.Number.ShouldBe(DuplicateKeyInUniqueIndexErrorNumber);
    }

    [Fact]
    public async Task LoginTokenCarriesNothingAboutClub_WhenUserIsClubAdmin()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (int userId, CreateUserCommand user) = await ClubAdminTestApi.CreateUserAsync(_client);
        IReadOnlyList<string> claimsBefore = await LoginClaimsAsync(user);
        await ClubAdminTestApi.AppointAsync(_client, userId, clubId);

        // Act
        IReadOnlyList<string> claimsAfter = await LoginClaimsAsync(user);

        // Assert
        claimsAfter.ShouldBe(claimsBefore);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenCallerIsNotAdmin()
    {
        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_nonAdminClient, 1, null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_anonymousClient, 1, null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AppointsLinkedUser_ToTheAthletesClub()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (ClaimTestUser user, _) = await CreateLinkedUserAsync(clubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, user.UserId, clubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_client, user.UserId)).ShouldBe(clubId);
    }

    [Fact]
    public async Task ReturnsConflict_WhenLinkedUserIsAppointedToAnotherClub()
    {
        // Arrange
        int athleteClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (ClaimTestUser user, _) = await CreateLinkedUserAsync(athleteClubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, user.UserId, otherClubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.ClubAdminsAthleteNotInClub);
        (await GetRecordsAsync(user.UserId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ReturnsConflict_WhenLinkedAthleteHasNoClubToday()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (ClaimTestUser user, string slug) = await CreateLinkedUserAsync(clubId);
        int athleteId = await AthleteClaimTestApi.GetAthleteIdAsync(fixture, slug);
        await fixture.ExecuteSqlAsync($"DELETE FROM ClubHistory WHERE AthleteId = {athleteId}");

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, user.UserId, clubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.ClubAdminsAthleteNotInClub);
    }

    [Fact]
    public async Task ReturnsConflict_WhenLinkedAthleteSwitchesClubLater()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        int nextClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (ClaimTestUser user, string slug) = await CreateLinkedUserAsync(clubId);
        DateOnly later = DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(2);
        (await AthleteClaimTestApi.AddClubHistoryEntryAsync(_client, slug, nextClubId, later)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, user.UserId, clubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.ClubAdminsAthleteNotInClub);
    }

    [Fact]
    public async Task RemovesLinkedUsersAppointment()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (ClaimTestUser user, _) = await CreateLinkedUserAsync(clubId);
        await ClubAdminTestApi.AppointAsync(_client, user.UserId, clubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, user.UserId, null, confirmed: true);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_client, user.UserId)).ShouldBeNull();
    }

    [Fact]
    public async Task AppointsToAnyClub_AfterTheLinkIsUndone()
    {
        // Arrange
        int athleteClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_client);
        (ClaimTestUser user, _) = await CreateLinkedUserAsync(athleteClubId);
        (await AthleteClaimTestApi.PostAsync(user.Client, "/users/me/athlete/undo")).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(_client, user.UserId, otherClubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_client, user.UserId)).ShouldBe(otherClubId);
    }

    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        return error?.Code;
    }

    private async Task<IReadOnlyList<string>> LoginClaimsAsync(CreateUserCommand user)
    {
        HttpResponseMessage response = await _anonymousClient.PostAsJsonAsync(
            "/users/login", new LoginCommand(user.UserName, user.Password), CancellationToken.None);
        response.EnsureSuccessStatusCode();
        AuthenticatedResponse? body = await response.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
        JsonWebToken token = new(body!.AccessToken);

        // Timestamps and the token id differ per login; every other claim must stay the same.
        string[] perLogin = ["exp", "iat", "nbf", "jti", "auth_time"];
        return token.Claims
            .Where(c => !perLogin.Contains(c.Type))
            .Select(c => $"{c.Type}={c.Value}")
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private async Task<(ClaimTestUser User, string Slug)> CreateLinkedUserAsync(int clubId)
    {
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_client, clubId: clubId, clubStartDate: new DateOnly(2020, 1, 1));
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _client);
        _users.Add(user);
        await AthleteClaimTestApi.LinkAsync(_client, user, slug);
        return (user, slug);
    }

    private async Task<List<ClubAdmin>> GetRecordsAsync(int userId)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await dbContext.Set<ClubAdmin>()
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderBy(a => a.ClubAdminId)
            .ToListAsync(CancellationToken.None);
    }
}
