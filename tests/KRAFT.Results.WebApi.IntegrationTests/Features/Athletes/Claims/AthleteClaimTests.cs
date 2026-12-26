using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Microsoft.Data.SqlClient;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;

[Collection(nameof(UsersCollection))]
public sealed class AthleteClaimTests(CollectionFixture fixture) : IAsyncDisposable
{
    // https://learn.microsoft.com/sql/relational-databases/errors-events/database-engine-events-and-errors-2000-to-2999
    private const int DuplicateKeyInUniqueIndexErrorNumber = 2601;

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _anonymous = fixture.Factory!.CreateClient();
    private readonly List<ClaimTestUser> _users = [];

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _anonymous.Dispose();

        foreach (ClaimTestUser user in _users)
        {
            user.Client.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task OffersClaim_WhenUserHasNoAthleteAndAthleteHasNoUser()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();

        // Act
        AthleteClaimState? state = await AthleteClaimTestApi.GetStateAsync(user.Client, slug);

        // Assert
        state.ShouldBe(AthleteClaimState.CanClaim);
    }

    [Fact]
    public async Task ShowsWaitingClaim_AfterRequesting()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();

        // Act
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Assert
        AthleteClaimState? state = await AthleteClaimTestApi.GetStateAsync(user.Client, slug);
        state!.Offer.ShouldBe(AthleteClaimOffer.Waiting);
        state.ClaimId.ShouldBe(claimId);
        state.RequestedOn.ShouldNotBeNull();
    }

    [Fact]
    public async Task RecordsWhoAskedAndWhen_WhenRequesting()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        DateTime before = DateTime.UtcNow.AddSeconds(-1);

        // Act
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Assert
        AthleteClaim claim = await AthleteClaimTestApi.GetClaimAsync(fixture, claimId);
        claim.Status.ShouldBe(AthleteClaimStatus.Waiting);
        claim.UserId.ShouldBe(user.UserId);
        claim.Username.ShouldBe(user.Command.UserName);
        claim.RequestedBy.ShouldBe(user.Command.UserName);
        claim.RequestedOn.ShouldBeGreaterThan(before);
    }

    [Fact]
    public async Task DoesNotOfferOtherAthletes_WhileUserHasWaitingClaim()
    {
        // Arrange
        string claimed = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        string other = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.RequestClaimAsync(user.Client, claimed);

        // Act
        AthleteClaimState? state = await AthleteClaimTestApi.GetStateAsync(user.Client, other);

        // Assert
        state.ShouldBe(AthleteClaimState.NotOffered);
    }

    [Fact]
    public async Task ReturnsConflict_WhenUserAlreadyHasWaitingClaim()
    {
        // Arrange
        string claimed = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        string other = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.RequestClaimAsync(user.Client, claimed);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.RequestAsync(user.Client, other);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.AthleteClaimsUserHasClaim);
    }

    [Fact]
    public async Task DoesNotOfferAthlete_WhenAthleteBelongsToAnotherUser()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser owner = await CreateUserAsync();
        ClaimTestUser other = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, owner, slug);

        // Act
        AthleteClaimState? state = await AthleteClaimTestApi.GetStateAsync(other.Client, slug);

        // Assert
        state.ShouldBe(AthleteClaimState.NotOffered);
    }

    [Fact]
    public async Task ReturnsConflict_WhenAthleteBelongsToAnotherUser()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser owner = await CreateUserAsync();
        ClaimTestUser other = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, owner, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.RequestAsync(other.Client, slug);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.AthleteClaimsAthleteLinked);
    }

    [Fact]
    public async Task ShowsMine_OnUsersOwnAthlete()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, slug);

        // Act
        AthleteClaimState? state = await AthleteClaimTestApi.GetStateAsync(user.Client, slug);

        // Assert
        state.ShouldBe(AthleteClaimState.Mine);
    }

    [Fact]
    public async Task DoesNotOfferOtherAthletes_WhenUserHasAthlete()
    {
        // Arrange
        string mine = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        string other = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, mine);

        // Act
        AthleteClaimState? state = await AthleteClaimTestApi.GetStateAsync(user.Client, other);

        // Assert
        state.ShouldBe(AthleteClaimState.NotOffered);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenVisitorAsksForClaimState()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);

        // Act
        HttpResponseMessage response = await _anonymous.GetAsync($"/athletes/{slug}/claim", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsNotFound_WhenAthleteDoesNotExist()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.RequestAsync(user.Client, "no-such-athlete");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task WithdrawsClaimAndOffersItAgain_WhenOwnerWithdraws()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(user.Client, $"/claims/{claimId}/withdraw");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        AthleteClaim claim = await AthleteClaimTestApi.GetClaimAsync(fixture, claimId);
        claim.Status.ShouldBe(AthleteClaimStatus.Withdrawn);
        claim.WithdrawnBy.ShouldBe(user.Command.UserName);
        claim.WithdrawnOn.ShouldNotBeNull();
        (await AthleteClaimTestApi.GetStateAsync(user.Client, slug)).ShouldBe(AthleteClaimState.CanClaim);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenWithdrawingSomeoneElsesClaim()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser owner = await CreateUserAsync();
        ClaimTestUser other = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(owner.Client, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(other.Client, $"/claims/{claimId}/withdraw");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await AthleteClaimTestApi.GetClaimAsync(fixture, claimId)).Status.ShouldBe(AthleteClaimStatus.Waiting);
    }

    [Fact]
    public async Task ApprovesClaimAndRecordsWhoAnswered()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/approve");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        AthleteClaim claim = await AthleteClaimTestApi.GetClaimAsync(fixture, claimId);
        claim.Status.ShouldBe(AthleteClaimStatus.Approved);
        claim.AnsweredBy.ShouldBe(Constants.TestUser.Username);
        claim.AnsweredOn.ShouldNotBeNull();
    }

    [Fact]
    public async Task RejectsOtherWaitingClaimsOnSameAthlete_WhenApprovingOne()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser first = await CreateUserAsync();
        ClaimTestUser second = await CreateUserAsync();
        int firstClaimId = await AthleteClaimTestApi.RequestClaimAsync(first.Client, slug);
        int secondClaimId = await AthleteClaimTestApi.RequestClaimAsync(second.Client, slug);

        // Act
        await AthleteClaimTestApi.ApproveAsync(_admin, firstClaimId);

        // Assert
        AthleteClaim rival = await AthleteClaimTestApi.GetClaimAsync(fixture, secondClaimId);
        rival.Status.ShouldBe(AthleteClaimStatus.Rejected);
        rival.AnsweredBy.ShouldBe(Constants.TestUser.Username);
    }

    [Fact]
    public async Task ReturnsConflict_WhenClaimIsAlreadyAnswered()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);
        await AthleteClaimTestApi.ApproveAsync(_admin, claimId);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/reject");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.AthleteClaimsNotWaiting);
    }

    [Fact]
    public async Task ReturnsNotFound_WhenAnsweringClaimThatDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{int.MaxValue}/approve");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task LetsUserTryAgain_AfterRejection()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);
        (await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/reject")).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.RequestAsync(user.Client, slug);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AthleteClaimTestApi.GetClaimAsync(fixture, claimId)).Status.ShouldBe(AthleteClaimStatus.Rejected);
    }

    [Fact]
    public async Task ListsWaitingClaimsOldestFirst_WithUserAndAthleteDetails()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, new DateOnly(1994, 5, 1));
        ClaimTestUser first = await CreateUserAsync();
        ClaimTestUser second = await CreateUserAsync();
        int firstClaimId = await AthleteClaimTestApi.RequestClaimAsync(first.Client, slug);
        int secondClaimId = await AthleteClaimTestApi.RequestClaimAsync(second.Client, slug);

        // Act
        IReadOnlyList<WaitingAthleteClaim> waiting = await AthleteClaimTestApi.GetWaitingAsync(_admin);

        // Assert
        List<WaitingAthleteClaim> mine = waiting.Where(c => c.AthleteSlug == slug).ToList();
        mine.Select(c => c.ClaimId).ShouldBe([firstClaimId, secondClaimId]);
        WaitingAthleteClaim row = mine[0];
        row.UserName.ShouldBe($"{first.Command.FirstName} {first.Command.LastName}");
        row.UserEmail.ShouldBe(first.Command.Email);
        row.AthleteBirthYear.ShouldBe(1994);
        row.AthleteClub.ShouldNotBeNullOrEmpty();
        row.ClaimantCount.ShouldBe(2);
    }

    [Fact]
    public async Task MarksWaitingClaim_WhenUserRegisteredTheAccountThemselves()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        using HttpClient selfRegistered = await AthleteClaimTestApi.RegisterSignedInUserAsync(fixture);
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(selfRegistered, slug);

        // Act
        IReadOnlyList<WaitingAthleteClaim> waiting = await AthleteClaimTestApi.GetWaitingAsync(_admin);

        // Assert
        waiting.Single(c => c.ClaimId == claimId).UserIsSelfRegistered.ShouldBeTrue();
    }

    [Fact]
    public async Task DoesNotMarkWaitingClaim_WhenAdminCreatedTheAccount()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Act
        IReadOnlyList<WaitingAthleteClaim> waiting = await AthleteClaimTestApi.GetWaitingAsync(_admin);

        // Assert
        waiting.Single(c => c.ClaimId == claimId).UserIsSelfRegistered.ShouldBeFalse();
    }

    [Fact]
    public async Task ListsAnsweredClaimsNewestFirst_WithoutWithdrawnOnes()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser rejected = await CreateUserAsync();
        ClaimTestUser withdrawn = await CreateUserAsync();
        ClaimTestUser approved = await CreateUserAsync();
        int rejectedId = await AthleteClaimTestApi.RequestClaimAsync(rejected.Client, slug);
        (await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{rejectedId}/reject")).EnsureSuccessStatusCode();
        int withdrawnId = await AthleteClaimTestApi.RequestClaimAsync(withdrawn.Client, slug);
        (await AthleteClaimTestApi.PostAsync(withdrawn.Client, $"/claims/{withdrawnId}/withdraw")).EnsureSuccessStatusCode();
        int approvedId = await AthleteClaimTestApi.LinkAsync(_admin, approved, slug);

        // Act
        PagedResponse<AnsweredAthleteClaim> answered = await AthleteClaimTestApi.GetAnsweredAsync(_admin);

        // Assert
        answered.PageSize.ShouldBe(20);
        List<AnsweredAthleteClaim> mine = answered.Items.Where(c => c.AthleteSlug == slug).ToList();
        mine.Select(c => (c.ClaimId, c.Outcome)).ShouldBe(
        [
            (approvedId, AnsweredAthleteClaimOutcome.Approved),
            (rejectedId, AnsweredAthleteClaimOutcome.Rejected),
        ]);
        mine[0].AnsweredBy.ShouldBe(Constants.TestUser.Username);
        mine[0].UserEmail.ShouldBe(approved.Command.Email);
    }

    [Fact]
    public async Task UndoesLinkAndFreesAthlete_WhenAdminUndoes()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser owner = await CreateUserAsync();
        ClaimTestUser other = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.LinkAsync(_admin, owner, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/undo");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        AthleteClaim claim = await AthleteClaimTestApi.GetClaimAsync(fixture, claimId);
        claim.Status.ShouldBe(AthleteClaimStatus.Undone);
        claim.UndoneBy.ShouldBe(Constants.TestUser.Username);
        (await AthleteClaimTestApi.GetStateAsync(other.Client, slug)).ShouldBe(AthleteClaimState.CanClaim);
        (await AthleteClaimTestApi.GetAnsweredAsync(_admin)).Items.Single(c => c.ClaimId == claimId).Outcome
            .ShouldBe(AnsweredAthleteClaimOutcome.Undone);
    }

    [Fact]
    public async Task ReturnsConflict_WhenUndoingClaimThatIsNotApproved()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/undo");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.AthleteClaimsNotApproved);
    }

    [Fact]
    public async Task UserEndsOwnLink_AndAthleteCanBeClaimedAgain()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.LinkAsync(_admin, user, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(user.Client, "/users/me/athlete/undo");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        AthleteClaim claim = await AthleteClaimTestApi.GetClaimAsync(fixture, claimId);
        claim.Status.ShouldBe(AthleteClaimStatus.Undone);
        claim.UndoneBy.ShouldBe(user.Command.UserName);
        (await AthleteClaimTestApi.GetStateAsync(user.Client, slug)).ShouldBe(AthleteClaimState.CanClaim);
    }

    [Fact]
    public async Task ReturnsNotFound_WhenUserWithoutAthleteEndsLink()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(user.Client, "/users/me/athlete/undo");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task MeAnswersUsersAthlete_WhenLinked()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, slug);

        // Act
        CurrentUser? me = await user.Client.GetFromJsonAsync<CurrentUser>("/users/me", CancellationToken.None);

        // Assert
        me!.Athlete.ShouldNotBeNull();
        me.Athlete.Slug.ShouldBe(slug);
    }

    [Fact]
    public async Task MeAnswersNoAthlete_WhileClaimIsWaiting()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Act
        CurrentUser? me = await user.Client.GetFromJsonAsync<CurrentUser>("/users/me", CancellationToken.None);

        // Assert
        me!.Athlete.ShouldBeNull();
    }

    [Fact]
    public async Task MeAnswersWaitingClaimOnKraft_WhileClaimIsWaitingAndClubHasNoAdmin()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubId, clubStartDate: new DateOnly(2020, 1, 1));
        string name = await AthleteClaimTestApi.GetAthleteNameAsync(_admin, slug);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Act
        CurrentUser? me = await user.Client.GetFromJsonAsync<CurrentUser>("/users/me", CancellationToken.None);

        // Assert
        me!.WaitingClaim.ShouldBe(new CurrentUserClaim(slug, name, WaitsOnClub: false));
    }

    [Fact]
    public async Task MeAnswersWaitingClaimOnClub_WhenAthletesClubHasAnAdmin()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (int clubAdminId, _) = await ClubAdminTestApi.CreateUserAsync(_admin);
        await ClubAdminTestApi.AppointAsync(_admin, clubAdminId, clubId);
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubId, clubStartDate: new DateOnly(2020, 1, 1));
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Act
        CurrentUser? me = await user.Client.GetFromJsonAsync<CurrentUser>("/users/me", CancellationToken.None);

        // Assert
        me!.WaitingClaim.ShouldNotBeNull();
        me.WaitingClaim.WaitsOnClub.ShouldBeTrue();
    }

    [Fact]
    public async Task MeAnswersNoWaitingClaim_AfterRejection()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);
        (await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/reject")).EnsureSuccessStatusCode();

        // Act
        CurrentUser? me = await user.Client.GetFromJsonAsync<CurrentUser>("/users/me", CancellationToken.None);

        // Assert
        me!.WaitingClaim.ShouldBeNull();
    }

    [Fact]
    public async Task MeAnswersNoWaitingClaim_WhenLinked()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, slug);

        // Act
        CurrentUser? me = await user.Client.GetFromJsonAsync<CurrentUser>("/users/me", CancellationToken.None);

        // Assert
        me!.WaitingClaim.ShouldBeNull();
    }

    [Fact]
    public async Task SearchAnswersAlike_ForLinkedAndUnlinkedAthlete()
    {
        // Arrange
        string lastName = Guid.NewGuid().ToString("N")[..20];
        DateOnly dateOfBirth = new(1994, 5, 1);
        string linked = await AthleteClaimTestApi.CreateAthleteAsync(_admin, dateOfBirth, lastName: lastName);
        string unlinked = await AthleteClaimTestApi.CreateAthleteAsync(_admin, dateOfBirth, lastName: lastName);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, linked);

        // Act
        JsonElement[]? found = await _anonymous.GetFromJsonAsync<JsonElement[]>($"/athletes?search={lastName}", CancellationToken.None);

        // Assert
        found!.Length.ShouldBe(2);
        found.Select(a => a.GetProperty("slug").GetString()).ShouldBe([linked, unlinked], ignoreOrder: true);
        string[] withoutIdentity = found.Select(WithoutNameAndSlug).ToArray();
        withoutIdentity[0].ShouldBe(withoutIdentity[1]);
    }

    [Fact]
    public async Task MeReturnsUnauthorized_ForVisitor()
    {
        // Act
        HttpResponseMessage response = await _anonymous.GetAsync("/users/me", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("GET", "/claims/waiting")]
    [InlineData("GET", "/claims/answered")]
    [InlineData("POST", "/claims/1/approve")]
    [InlineData("POST", "/claims/1/reject")]
    [InlineData("POST", "/claims/1/undo")]
    public async Task ReturnsForbidden_WhenCallerIsNotGlobalAdmin(string method, string path)
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        using HttpRequestMessage request = new(new HttpMethod(method), path);

        // Act
        HttpResponseMessage response = await user.Client.SendAsync(request, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DatabaseRefusesSecondActiveClaim_ForOneUser()
    {
        // Arrange
        string first = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        string second = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.RequestClaimAsync(user.Client, first);
        int secondAthleteId = await AthleteClaimTestApi.GetAthleteIdAsync(fixture, second);
        int userId = user.UserId;

        // Act
        SqlException exception = await Should.ThrowAsync<SqlException>(() => fixture.ExecuteSqlAsync(
            $"INSERT INTO AthleteClaims (UserId, Username, AthleteId, Status, RequestedOn, RequestedBy) VALUES ({userId}, 'x', {secondAthleteId}, 'Waiting', SYSUTCDATETIME(), 'x')"));

        // Assert
        exception.Number.ShouldBe(DuplicateKeyInUniqueIndexErrorNumber);
    }

    [Fact]
    public async Task DatabaseRefusesSecondApprovedClaim_ForOneAthlete()
    {
        // Arrange
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin);
        ClaimTestUser owner = await CreateUserAsync();
        ClaimTestUser other = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, owner, slug);
        int athleteId = await AthleteClaimTestApi.GetAthleteIdAsync(fixture, slug);
        int otherUserId = other.UserId;

        // Act
        SqlException exception = await Should.ThrowAsync<SqlException>(() => fixture.ExecuteSqlAsync(
            $"INSERT INTO AthleteClaims (UserId, Username, AthleteId, Status, RequestedOn, RequestedBy) VALUES ({otherUserId}, 'x', {athleteId}, 'Approved', SYSUTCDATETIME(), 'x')"));

        // Assert
        exception.Number.ShouldBe(DuplicateKeyInUniqueIndexErrorNumber);
    }

    [Fact]
    public async Task ApprovesClaim_WhenClubAdminClaimsAthleteOfTheirClub()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubId, clubStartDate: new DateOnly(2020, 1, 1));
        ClaimTestUser user = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, user.UserId, clubId);
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/approve");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AthleteClaimTestApi.GetClaimAsync(fixture, claimId)).Status.ShouldBe(AthleteClaimStatus.Approved);
    }

    [Fact]
    public async Task ReturnsConflictAndKeepsClaimWaiting_WhenClubAdminClaimsAthleteOfAnotherClub()
    {
        // Arrange
        int adminClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        int athleteClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: athleteClubId, clubStartDate: new DateOnly(2020, 1, 1));
        ClaimTestUser user = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, user.UserId, adminClubId);
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/approve");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.AthleteClaimsClubAdminOfOtherClub);
        (await AthleteClaimTestApi.GetClaimAsync(fixture, claimId)).Status.ShouldBe(AthleteClaimStatus.Waiting);
    }

    [Fact]
    public async Task ReturnsConflict_WhenClubAdminClaimsAthleteWithNoClub()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubId, clubStartDate: new DateOnly(2020, 1, 1));
        int athleteId = await AthleteClaimTestApi.GetAthleteIdAsync(fixture, slug);
        await fixture.ExecuteSqlAsync($"DELETE FROM ClubHistory WHERE AthleteId = {athleteId}");
        ClaimTestUser user = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, user.UserId, clubId);
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/approve");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.AthleteClaimsClubAdminOfOtherClub);
    }

    [Fact]
    public async Task ReturnsConflict_WhenClubAdminClaimsAthleteWhoSwitchesClubLater()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        int nextClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(_admin, clubId: clubId, clubStartDate: new DateOnly(2020, 1, 1));
        (await AthleteClaimTestApi.AddClubHistoryEntryAsync(_admin, slug, nextClubId, DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(2)))
            .EnsureSuccessStatusCode();
        ClaimTestUser user = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, user.UserId, clubId);
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, slug);

        // Act
        HttpResponseMessage response = await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/approve");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.AthleteClaimsClubAdminOfOtherClub);
    }

    private static string WithoutNameAndSlug(JsonElement athlete)
    {
        JsonObject copy = JsonNode.Parse(athlete.GetRawText())!.AsObject();
        copy.Remove("name");
        copy.Remove("slug");
        return copy.ToJsonString();
    }

    private async Task<ClaimTestUser> CreateUserAsync()
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(user);
        return user;
    }
}
