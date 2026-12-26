using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

[Collection(nameof(UsersCollection))]
public sealed class ClubAdminRightsTests(CollectionFixture fixture) : IAsyncDisposable
{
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

    [Theory]
    [InlineData("approve")]
    [InlineData("reject")]
    public async Task ClubAdmin_AnswersClaimOnAthleteOfOwnClub(string action)
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubId);
        ClaimTestUser claimant = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(claimant.Client, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(clubAdmin.Client, $"/claims/{claimId}/{action}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        AthleteClaim claim = await AthleteClaimTestApi.GetClaimAsync(fixture, claimId);
        claim.Status.ShouldBe(action == "approve" ? AthleteClaimStatus.Approved : AthleteClaimStatus.Rejected);
        claim.AnsweredBy.ShouldBe(clubAdmin.Command.UserName);
    }

    [Theory]
    [InlineData("approve")]
    [InlineData("reject")]
    public async Task ReturnsForbidden_WhenAdminOfAnotherClubAnswersClaim(string action)
    {
        // Arrange
        int athleteClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (_, ClaimTestUser otherClubAdmin) = await CreateClubWithAdminAsync();
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: athleteClubId);
        ClaimTestUser claimant = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(claimant.Client, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(otherClubAdmin.Client, $"/claims/{claimId}/{action}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await AthleteClaimTestApi.GetClaimAsync(fixture, claimId)).Status.ShouldBe(AthleteClaimStatus.Waiting);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenClubAdminApprovesOwnClaim()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubId);
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(clubAdmin.Client, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(clubAdmin.Client, $"/claims/{claimId}/approve");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadProblemTitleAsync(response)).ShouldBe(ErrorCodes.AthleteClaimsOwnClaim);
        (await AthleteClaimTestApi.GetClaimAsync(fixture, claimId)).Status.ShouldBe(AthleteClaimStatus.Waiting);
    }

    [Fact]
    public async Task GlobalAdmin_ApprovesOwnClaim()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(_admin, slug);

        try
        {
            // Act
            HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/approve");

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
        finally
        {
            await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/undo");
            await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/reject");
        }
    }

    [Fact]
    public async Task ClubAdmin_UndoesLinkOfAthleteInOwnClub()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubId);
        ClaimTestUser linked = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.LinkAsync(_admin, linked, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(clubAdmin.Client, $"/claims/{claimId}/undo");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        AthleteClaim claim = await AthleteClaimTestApi.GetClaimAsync(fixture, claimId);
        claim.Status.ShouldBe(AthleteClaimStatus.Undone);
        claim.UndoneBy.ShouldBe(clubAdmin.Command.UserName);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenAdminOfAnotherClubUndoesLink()
    {
        // Arrange
        int athleteClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (_, ClaimTestUser otherClubAdmin) = await CreateClubWithAdminAsync();
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: athleteClubId);
        ClaimTestUser linked = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.LinkAsync(_admin, linked, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(otherClubAdmin.Client, $"/claims/{claimId}/undo");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await AthleteClaimTestApi.GetClaimAsync(fixture, claimId)).Status.ShouldBe(AthleteClaimStatus.Approved);
    }

    [Fact]
    public async Task RefusesRemovedClubAdmin_WhileTheirTokenIsStillValid()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubId);
        ClaimTestUser claimant = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(claimant.Client, slug);
        (await ClubAdminTestApi.ChangeAsync(_admin, clubAdmin.UserId, null, confirmed: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(clubAdmin.Client, $"/claims/{claimId}/approve");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await AthleteClaimTestApi.GetClaimAsync(fixture, claimId)).Status.ShouldBe(AthleteClaimStatus.Waiting);
    }

    [Fact]
    public async Task ClubAdmin_AppointsUserLinkedToAthleteOfOwnClub()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        ClaimTestUser linked = await CreateLinkedUserAsync(clubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(clubAdmin.Client, linked.UserId, clubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_admin, linked.UserId)).ShouldBe(clubId);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenClubAdminAppointsUserWithoutAthleteInClub()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        ClaimTestUser unlinked = await CreateUserAsync();

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(clubAdmin.Client, unlinked.UserId, clubId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_admin, unlinked.UserId)).ShouldBeNull();
    }

    [Fact]
    public async Task ReturnsForbidden_WhenClubAdminAppointsUserLinkedToAthleteOfAnotherClub()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser linkedElsewhere = await CreateLinkedUserAsync(otherClubId);

        // Act
        HttpResponseMessage toOwnClub = await ClubAdminTestApi.ChangeAsync(clubAdmin.Client, linkedElsewhere.UserId, clubId);
        HttpResponseMessage toOtherClub = await ClubAdminTestApi.ChangeAsync(clubAdmin.Client, linkedElsewhere.UserId, otherClubId);

        // Assert
        toOwnClub.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        toOtherClub.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_admin, linkedElsewhere.UserId)).ShouldBeNull();
    }

    [Fact]
    public async Task ClubAdmin_RemovesAnotherAdminOfOwnClub()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        ClaimTestUser second = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, second.UserId, clubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(clubAdmin.Client, second.UserId, null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_admin, second.UserId)).ShouldBeNull();
    }

    [Fact]
    public async Task ReturnsForbidden_WhenClubAdminRemovesAdminOfAnotherClub()
    {
        // Arrange
        (_, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        (int otherClubId, ClaimTestUser otherClubAdmin) = await CreateClubWithAdminAsync();
        ClaimTestUser otherSecond = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, otherSecond.UserId, otherClubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(clubAdmin.Client, otherClubAdmin.UserId, null, confirmed: true);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_admin, otherClubAdmin.UserId)).ShouldBe(otherClubId);
    }

    [Fact]
    public async Task ClubAdmin_StepsDown_WhenAnotherAdminRemains()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        ClaimTestUser second = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, second.UserId, clubId);

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(clubAdmin.Client, clubAdmin.UserId, null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        CurrentUser? me = await clubAdmin.Client.GetFromJsonAsync<CurrentUser>("/users/me", CancellationToken.None);
        me!.AdministeredClub.ShouldBeNull();
    }

    [Fact]
    public async Task ReturnsConflict_WhenClubAdminRemovesLastAdminEvenWhenConfirmed()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();

        // Act
        HttpResponseMessage response = await ClubAdminTestApi.ChangeAsync(clubAdmin.Client, clubAdmin.UserId, null, confirmed: true);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.ClubAdminsLastClubAdmin);
        (await ClubAdminTestApi.GetClubAdminClubIdAsync(_admin, clubAdmin.UserId)).ShouldBe(clubId);
    }

    [Fact]
    public async Task LeavesOneAdmin_WhenTwoAdminsRemoveEachOtherAtOnce()
    {
        // Arrange
        (int clubId, ClaimTestUser first) = await CreateClubWithAdminAsync();
        ClaimTestUser second = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, second.UserId, clubId);

        // Act
        HttpResponseMessage[] responses = await Task.WhenAll(
            ClubAdminTestApi.ChangeAsync(first.Client, second.UserId, null),
            ClubAdminTestApi.ChangeAsync(second.Client, first.UserId, null));

        // Assert
        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);

        // The loser is refused as last admin when the two overlap, or as no longer an admin when it ran second.
        responses.Single(r => r.StatusCode != HttpStatusCode.OK).StatusCode
            .ShouldBeOneOf(HttpStatusCode.Conflict, HttpStatusCode.Forbidden);
        int?[] clubs =
        [
            await ClubAdminTestApi.GetClubAdminClubIdAsync(_admin, first.UserId),
            await ClubAdminTestApi.GetClubAdminClubIdAsync(_admin, second.UserId),
        ];
        clubs.Count(c => c == clubId).ShouldBe(1);
    }

    [Fact]
    public async Task MeAnswersAdministeredClub()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        ClubDetails? club = await GetClubAsync(clubId);

        // Act
        CurrentUser? me = await clubAdmin.Client.GetFromJsonAsync<CurrentUser>("/users/me", CancellationToken.None);

        // Assert
        me!.AdministeredClub.ShouldBe(new CurrentUserClub(club!.Slug, club.Title));
    }

    [Fact]
    public async Task MeAnswersNoClub_ForUserWhoAdministersNone()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();

        // Act
        CurrentUser? me = await user.Client.GetFromJsonAsync<CurrentUser>("/users/me", CancellationToken.None);

        // Assert
        me!.AdministeredClub.ShouldBeNull();
    }

    [Fact]
    public async Task Panel_ListsClubsWaitingClaimsAdminsAndOtherLinkedUsers()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        ClubDetails? club = await GetClubAsync(clubId);
        string waitingSlug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, new DateOnly(2006, 3, 1), clubId);
        ClaimTestUser claimant = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(claimant.Client, waitingSlug);
        ClaimTestUser linked = await CreateLinkedUserAsync(clubId, new DateOnly(2005, 5, 5));
        ClaimTestUser linkedAdmin = await CreateLinkedUserAsync(clubId);
        await ClubAdminTestApi.AppointAsync(_admin, linkedAdmin.UserId, clubId);
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string otherSlug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: otherClubId);
        ClaimTestUser otherClaimant = await CreateUserAsync();
        await AthleteClaimTestApi.RequestClaimAsync(otherClaimant.Client, otherSlug);

        // Act
        ClubAdminPanel? panel = await clubAdmin.Client.GetFromJsonAsync<ClubAdminPanel>(
            $"/teams/{club!.Slug}/admin-panel", CancellationToken.None);

        // Assert
        panel!.ClubId.ShouldBe(clubId);
        WaitingAthleteClaim waiting = panel.WaitingClaims.ShouldHaveSingleItem();
        waiting.ClaimId.ShouldBe(claimId);
        waiting.UserEmail.ShouldBe(claimant.Command.Email);
        waiting.AthleteBirthYear.ShouldBe(2006);
        waiting.WaitsOnClub.ShouldBeTrue();
        waiting.UserIsSelfRegistered.ShouldBeFalse();
        panel.Admins.Select(a => (a.UserId, a.IsCaller)).ShouldBe([(clubAdmin.UserId, true), (linkedAdmin.UserId, false)]);
        panel.Admins[0].Name.ShouldBe($"{clubAdmin.Command.FirstName} {clubAdmin.Command.LastName}");
        ClubLinkedUser other = panel.LinkedUsers.ShouldHaveSingleItem();
        other.UserId.ShouldBe(linked.UserId);
        other.Email.ShouldBe(linked.Command.Email);
        other.AthleteBirthYear.ShouldBe(2005);
    }

    [Fact]
    public async Task Panel_MarksWaitingClaim_WhenUserRegisteredTheAccountThemselves()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        ClubDetails? club = await GetClubAsync(clubId);
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubId);
        using HttpClient selfRegistered = await AthleteClaimTestApi.RegisterSignedInUserAsync(fixture);
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(selfRegistered, slug);

        // Act
        ClubAdminPanel? panel = await clubAdmin.Client.GetFromJsonAsync<ClubAdminPanel>(
            $"/teams/{club!.Slug}/admin-panel", CancellationToken.None);

        // Assert
        WaitingAthleteClaim waiting = panel!.WaitingClaims.ShouldHaveSingleItem();
        waiting.ClaimId.ShouldBe(claimId);
        waiting.UserIsSelfRegistered.ShouldBeTrue();
    }

    [Fact]
    public async Task Panel_ReturnsForbidden_ForAdminOfAnotherClub()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClubDetails? club = await GetClubAsync(clubId);
        (_, ClaimTestUser otherClubAdmin) = await CreateClubWithAdminAsync();

        // Act
        HttpResponseMessage response = await otherClubAdmin.Client.GetAsync($"/teams/{club!.Slug}/admin-panel", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Panel_ReturnsForbidden_ForUserWhoAdministersNoClub()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClubDetails? club = await GetClubAsync(clubId);
        ClaimTestUser user = await CreateUserAsync();

        // Act
        HttpResponseMessage response = await user.Client.GetAsync($"/teams/{club!.Slug}/admin-panel", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Waiting_SaysClaimWaitsOnClub_OnlyWhenAthletesClubHasAdmin()
    {
        // Arrange
        (int clubWithAdminId, _) = await CreateClubWithAdminAsync();
        int clubWithoutAdminId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string withAdmin = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubWithAdminId);
        string withoutAdmin = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubWithoutAdminId);
        await AthleteClaimTestApi.RequestClaimAsync((await CreateUserAsync()).Client, withAdmin);
        await AthleteClaimTestApi.RequestClaimAsync((await CreateUserAsync()).Client, withoutAdmin);

        // Act
        IReadOnlyList<WaitingAthleteClaim> waiting = await AthleteClaimTestApi.GetWaitingAsync(_admin);

        // Assert
        waiting.Single(c => c.AthleteSlug == withAdmin).WaitsOnClub.ShouldBeTrue();
        waiting.Single(c => c.AthleteSlug == withoutAdmin).WaitsOnClub.ShouldBeFalse();
    }

    private static async Task<string?> ReadProblemTitleAsync(HttpResponseMessage response)
    {
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken.None));
        return problem.RootElement.GetProperty("title").GetString();
    }

    private async Task<ClubDetails?> GetClubAsync(int clubId)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        string slug = await dbContext.Set<Club>()
            .Where(c => c.ClubId == clubId)
            .Select(c => c.Slug)
            .SingleAsync(CancellationToken.None);
        return await _admin.GetFromJsonAsync<ClubDetails>($"/teams/{slug}", CancellationToken.None);
    }

    private async Task<(int ClubId, ClaimTestUser ClubAdmin)> CreateClubWithAdminAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser clubAdmin = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);
        return (clubId, clubAdmin);
    }

    private async Task<ClaimTestUser> CreateLinkedUserAsync(int clubId, DateOnly? dateOfBirth = null)
    {
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, dateOfBirth, clubId);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, slug);
        return user;
    }

    private async Task<ClaimTestUser> CreateUserAsync()
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(user);
        return user;
    }
}
