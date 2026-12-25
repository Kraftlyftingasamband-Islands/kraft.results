using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

// The numbers of requests that wait on the caller, beside "Mitt félag" and "Beiðnir" in the menu.
[Collection(nameof(NominationsCollection))]
public sealed class GetMyWaitingRequestsTests(CollectionFixture fixture) : IAsyncDisposable
{
    private const string Path = "/users/me/waiting-requests";

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly List<ClaimTestUser> _users = [];

    private static DateOnly Today => NominationTestApi.Today;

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
    public async Task ReturnsUnauthorized_ForVisitor()
    {
        // Arrange
        using HttpClient visitor = fixture.Factory!.CreateClient();

        // Act
        HttpResponseMessage response = await visitor.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AnswersNeitherNumber_ForUserWhoIsNoKindOfAdmin()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();

        // Act
        WaitingRequestCounts counts = await ReadAsync(user.Client);

        // Assert
        counts.Club.ShouldBeNull();
        counts.Kraft.ShouldBeNull();
    }

    [Fact]
    public async Task ClubAdmin_CountsClubsClaimsAndRequests_WithTheEarliestDeadline()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string soonMeet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 30);
        string laterMeet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 40);
        await RequestAsync(club.ClubId, soonMeet);
        await RequestAsync(club.ClubId, laterMeet);
        await RequestClaimAsync(club.ClubId);

        // Act
        WaitingRequestCounts counts = await ReadAsync(club.Admin.Client);

        // Assert
        counts.Club.ShouldBe(new WaitingRequestCount(3, Today.AddDays(30 - RegistrationDeadlines.RegistrationClosesDaysBefore)));
        counts.Kraft.ShouldBeNull();
    }

    [Fact]
    public async Task ClubAdmin_CountMatchesMittFelag()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await RequestAsync(club.ClubId, meet);
        await RequestClaimAsync(club.ClubId);

        // Act
        WaitingRequestCounts counts = await ReadAsync(club.Admin.Client);

        // Assert
        ClubAdminPanel panel = (await club.Admin.Client.GetFromJsonAsync<ClubAdminPanel>($"/teams/{club.Slug}/admin-panel", CancellationToken.None))!;
        counts.Club!.Count.ShouldBe(panel.WaitingClaims.Count + panel.UpcomingMeets.Sum(m => m.WaitingRequestCount));
    }

    [Fact]
    public async Task ClubAdmin_WithOnlyClaimsWaiting_HasNoDeadline()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        await RequestClaimAsync(club.ClubId);

        // Act
        WaitingRequestCounts counts = await ReadAsync(club.Admin.Client);

        // Assert
        counts.Club.ShouldBe(new WaitingRequestCount(1, null));
    }

    [Fact]
    public async Task ClubAdmin_DoesNotCountLapsedRequests()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await RequestAsync(club.ClubId, meet);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: RegistrationDeadlines.RegistrationClosesDaysBefore - 1);

        // Act
        WaitingRequestCounts counts = await ReadAsync(club.Admin.Client);

        // Assert
        counts.Club.ShouldBe(new WaitingRequestCount(0, null));
    }

    [Fact]
    public async Task GlobalAdmin_CountsWhatWaitsOnKraft_MatchingBeidnir()
    {
        // Arrange
        int clubWithoutAdmin = await ClubAdminTestApi.CreateClubAsync(_admin);
        Club clubWithAdmin = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await RequestAsync(clubWithoutAdmin, meet);
        await RequestClaimAsync(clubWithoutAdmin);
        await RequestAsync(clubWithAdmin.ClubId, meet);
        await RequestClaimAsync(clubWithAdmin.ClubId);

        // Act
        WaitingRequestCounts counts = await ReadAsync(_admin);

        // Assert
        IReadOnlyList<WaitingAthleteClaim> claims = await AthleteClaimTestApi.GetWaitingAsync(_admin);
        List<WaitingNominationRequest> requests = (await _admin.GetFromJsonAsync<List<WaitingNominationRequest>>("/nomination-requests/waiting-on-kraft", CancellationToken.None))!;
        counts.Kraft.ShouldBe(new WaitingRequestCount(
            claims.Count(c => !c.WaitsOnClub) + requests.Count,
            requests.Min(r => r.AnswerBy)));
        counts.Club.ShouldBeNull();
    }

    [Fact]
    public async Task GlobalAdminWhoAdministersClub_GetsBothNumbers()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        await RequestClaimAsync(club.ClubId);
        int adminUserId = await ClubAdminTestApi.GetSeededUserIdAsync(_admin);
        await ClubAdminTestApi.AppointAsync(_admin, adminUserId, club.ClubId);

        try
        {
            // Act
            WaitingRequestCounts counts = await ReadAsync(_admin);

            // Assert
            counts.Club.ShouldBe(new WaitingRequestCount(1, null));
            counts.Kraft.ShouldNotBeNull();
        }
        finally
        {
            (await ClubAdminTestApi.ChangeAsync(_admin, adminUserId, null, confirmed: true)).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task ClubAdmin_RevisionChanges_WhenOneClaimArrivesAndAnotherIsAnswered()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        int answered = await RequestClaimAsync(club.ClubId);
        WaitingRequestCounts before = await ReadAsync(club.Admin.Client);
        await RequestClaimAsync(club.ClubId);
        await AthleteClaimTestApi.ApproveAsync(_admin, answered);

        // Act
        WaitingRequestCounts after = await ReadAsync(club.Admin.Client);

        // Assert
        after.Club.ShouldBe(before.Club);
        after.Revision.ShouldNotBe(before.Revision);
    }

    [Fact]
    public async Task ClubAdmin_RevisionStaysTheSame_WhileNothingWaitingChanges()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        await RequestClaimAsync(club.ClubId);
        WaitingRequestCounts before = await ReadAsync(club.Admin.Client);

        // Act
        WaitingRequestCounts after = await ReadAsync(club.Admin.Client);

        // Assert
        after.Revision.ShouldBe(before.Revision);
    }

    [Fact]
    public async Task ClubAdmin_RevisionChanges_WhenARegistrationRequestArrives()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        WaitingRequestCounts before = await ReadAsync(club.Admin.Client);

        // Act
        await RequestAsync(club.ClubId, meet);

        // Assert
        (await ReadAsync(club.Admin.Client)).Revision.ShouldNotBe(before.Revision);
    }

    [Fact]
    public async Task GlobalAdmin_RevisionChanges_WhenARequestArrivesThatWaitsOnAClub()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        WaitingRequestCounts before = await ReadAsync(_admin);

        // Act
        await RequestAsync(club.ClubId, meet);

        // Assert
        WaitingRequestCounts after = await ReadAsync(_admin);
        after.Kraft!.Count.ShouldBe(before.Kraft!.Count);
        after.Revision.ShouldNotBe(before.Revision);
    }

    [Fact]
    public async Task GlobalAdmin_RevisionChanges_WhenAClaimArrivesThatWaitsOnAClub()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        WaitingRequestCounts before = await ReadAsync(_admin);

        // Act
        await RequestClaimAsync(club.ClubId);

        // Assert
        WaitingRequestCounts after = await ReadAsync(_admin);
        after.Kraft!.Count.ShouldBe(before.Kraft!.Count);
        after.Revision.ShouldNotBe(before.Revision);
    }

    private static async Task<WaitingRequestCounts> ReadAsync(HttpClient client)
    {
        HttpResponseMessage response = await client.GetAsync(Path, CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<WaitingRequestCounts>(CancellationToken.None))!;
    }

    // A lifter of the club, linked to a user, asks to be registered for the meet.
    private async Task RequestAsync(int clubId, string meet)
    {
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        ClaimTestUser lifter = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, lifter, athlete);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, athlete);

        HttpResponseMessage response = await lifter.Client.PostAsJsonAsync(
            $"/meets/{meet}/nominations/requests",
            new RequestNominationCommand("open", weightCategoryId),
            CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    // A user asks to be linked to an athlete of the club.
    private async Task<int> RequestClaimAsync(int clubId)
    {
        string athlete = await AthleteClaimTestApi.CreateAthleteAsync(_admin, new DateOnly(2000, 1, 1), clubId);
        ClaimTestUser claimant = await CreateUserAsync();
        return await AthleteClaimTestApi.RequestClaimAsync(claimant.Client, athlete);
    }

    private async Task<ClaimTestUser> CreateUserAsync()
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(user);
        return user;
    }

    private async Task<Club> CreateClubWithAdminAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser clubAdmin = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);

        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        string clubSlug = await dbContext.Set<KRAFT.Results.WebApi.Features.Clubs.Club>()
            .Where(c => c.ClubId == clubId)
            .Select(c => c.Slug)
            .SingleAsync(CancellationToken.None);

        return new Club(clubId, clubSlug, clubAdmin);
    }

    private sealed record class Club(int ClubId, string Slug, ClaimTestUser Admin);
}
