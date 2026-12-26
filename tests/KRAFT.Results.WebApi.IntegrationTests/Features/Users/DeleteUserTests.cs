using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[Collection(nameof(UsersCollection))]
public sealed class DeleteUserTests(CollectionFixture fixture)
{
    private const string BasePath = "/users";

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();

    [Fact]
    public async Task WithdrawsWaitingClaimAndKeepsIt_WhenDeletingUser()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_authorizedHttpClient);
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _authorizedHttpClient);
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);
        user.Client.Dispose();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync($"{BasePath}/{user.UserId}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        AthleteClaim claim = await AthleteClaimTestApi.GetClaimAsync(fixture, claimId);
        claim.Status.ShouldBe(AthleteClaimStatus.Withdrawn);
        claim.WithdrawnBy.ShouldBe(Constants.TestUser.Username);
        claim.UserId.ShouldBeNull();
        claim.Username.ShouldBe(user.Command.UserName);
    }

    [Fact]
    public async Task UndoesApprovedClaimSoAthleteIsFree_WhenDeletingUser()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_authorizedHttpClient);
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _authorizedHttpClient);
        ClaimTestUser other = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _authorizedHttpClient);
        int claimId = await AthleteClaimTestApi.LinkAsync(_authorizedHttpClient, user, slug);
        user.Client.Dispose();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync($"{BasePath}/{user.UserId}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        AthleteClaim claim = await AthleteClaimTestApi.GetClaimAsync(fixture, claimId);
        claim.Status.ShouldBe(AthleteClaimStatus.Undone);
        claim.UndoneBy.ShouldBe(Constants.TestUser.Username);
        (await AthleteClaimTestApi.GetStateAsync(other.Client, slug)).ShouldBe(AthleteClaimState.CanClaim);
        other.Client.Dispose();
    }

    [Fact]
    public async Task RejectsTokenOfDeletedUser_WhenNewAccountTakesItsUsername()
    {
        // Arrange
        ClaimTestUser deleted = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _authorizedHttpClient);
        (await _authorizedHttpClient.DeleteAsync($"{BasePath}/{deleted.UserId}", CancellationToken.None)).EnsureSuccessStatusCode();
        CreateUserCommand successor = new CreateUserCommandBuilder().WithUsername(deleted.Command.UserName).Build();
        (await _authorizedHttpClient.PostAsJsonAsync(BasePath, successor, CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await deleted.Client.GetAsync($"{BasePath}/me", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        deleted.Client.Dispose();
    }

    [Fact]
    public async Task ReturnsNoContent_WhenSuccessful()
    {
        // Arrange
        int userId = await CreateUserAsync();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            $"{BasePath}/{userId}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ReturnsNotFound_WithErrorCode_WhenUserDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            $"{BasePath}/{int.MaxValue}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Users.NotFound");
    }

    [Fact]
    public async Task ReturnsConflict_WhenDeletingSelf()
    {
        // Arrange — the test auth handler uses the seeded test user
        int selfUserId = await GetSeededUserIdAsync();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            $"{BasePath}/{selfUserId}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Users.CannotDeleteSelf");
    }

    [Fact]
    public async Task ReturnsConflict_WithLastClubAdminCode_WhenDeletingClubsLastAdminUnconfirmed()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_authorizedHttpClient);
        int userId = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_authorizedHttpClient, userId, clubId);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            $"{BasePath}/{userId}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("ClubAdmins.LastClubAdmin");
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_authorizedHttpClient, userId)).ShouldBe(clubId);
    }

    [Fact]
    public async Task EndsClubAdminRecordAndKeepsUsername_WhenDeletingClubsLastAdminConfirmed()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_authorizedHttpClient);
        (int userId, CreateUserCommand user) = await ClubAdminTestApi.CreateUserAsync(_authorizedHttpClient);
        await ClubAdminTestApi.AppointAsync(_authorizedHttpClient, userId, clubId);
        int recordId = (await GetClubAdminRecordsAsync(a => a.UserId == userId)).Single().ClubAdminId;

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            $"{BasePath}/{userId}?confirmed=true", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        ClubAdmin record = (await GetClubAdminRecordsAsync(a => a.ClubAdminId == recordId)).ShouldHaveSingleItem();
        record.UserId.ShouldBeNull();
        record.Username.ShouldBe(user.UserName);
        record.EndedOn.ShouldNotBeNull();
        record.EndedBy.ShouldBe(Constants.TestUser.Username);
    }

    [Fact]
    public async Task DeletesClubAdminWithoutConfirmation_WhenClubHasAnotherAdmin()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_authorizedHttpClient);
        int userId = await CreateUserAsync();
        int otherUserId = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_authorizedHttpClient, userId, clubId);
        await ClubAdminTestApi.AppointAsync(_authorizedHttpClient, otherUserId, clubId);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            $"{BasePath}/{userId}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_authorizedHttpClient, otherUserId)).ShouldBe(clubId);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenUserIsNotAdmin()
    {
        // Arrange
        int userId = await CreateUserAsync();

        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.DeleteAsync(
            $"{BasePath}/{userId}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenNotAuthenticated()
    {
        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.DeleteAsync(
            $"{BasePath}/1", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<int> CreateUserAsync()
    {
        CreateUserCommand createCommand = new CreateUserCommandBuilder().Build();
        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(BasePath, createCommand, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();

        List<UserSummary>? users = await _authorizedHttpClient.GetFromJsonAsync<List<UserSummary>>(BasePath, CancellationToken.None);
        UserSummary user = users!.First(u => u.Email == createCommand.Email);

        return user.UserId;
    }

    private async Task<List<ClubAdmin>> GetClubAdminRecordsAsync(System.Linq.Expressions.Expression<Func<ClubAdmin, bool>> predicate)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await dbContext.Set<ClubAdmin>().AsNoTracking().Where(predicate).ToListAsync(CancellationToken.None);
    }

    private async Task<int> GetSeededUserIdAsync()
    {
        List<UserSummary>? users = await _authorizedHttpClient.GetFromJsonAsync<List<UserSummary>>(BasePath, CancellationToken.None);
        UserSummary user = users!.First(u => u.Email == Constants.TestUser.Email);
        return user.UserId;
    }
}
