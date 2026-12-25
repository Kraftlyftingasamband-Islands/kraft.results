using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

// The answers to an athlete that the front page tells about until the athlete has looked ("Svör til keppanda").
[Collection(nameof(NominationsCollection))]
public sealed class UnseenAnswersTests(CollectionFixture fixture) : IAsyncDisposable
{
    private const string Path = "/users/me/waiting-requests";
    private const string SeenPath = "/users/me/answers-seen";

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
    public async Task MarkingSeen_ReturnsUnauthorized_ForVisitor()
    {
        // Arrange
        using HttpClient visitor = fixture.Factory!.CreateClient();

        // Act
        HttpResponseMessage response = await visitor.PostAsync(SeenPath, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task NewUser_HasNoAnswers()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();

        // Act
        WaitingRequestCounts counts = await ReadAsync(user.Client);

        // Assert
        counts.Answers.ShouldBeEmpty();
    }

    [Fact]
    public async Task ApprovedClaim_IsAnAnswer_NamingTheAthlete()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        ClaimTestUser user = await CreateUserAsync();

        // Act
        await AthleteClaimTestApi.LinkAsync(_admin, user, athlete);

        // Assert
        UnseenAnswer answer = (await ReadAsync(user.Client)).Answers.ShouldHaveSingleItem();
        answer.Kind.ShouldBe(UnseenAnswerKind.ClaimApproved);
        answer.AthleteSlug.ShouldBe(athlete);
        answer.AthleteName.ShouldBe(await AthleteClaimTestApi.GetAthleteNameAsync(_admin, athlete));
    }

    [Fact]
    public async Task RejectedClaim_IsAnAnswer_LinkingToTheClaimedAthlete()
    {
        // Arrange
        string athlete = await AthleteClaimTestApi.CreateAthleteAsync(_admin, new DateOnly(2000, 1, 1));
        ClaimTestUser user = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.RequestClaimAsync(user.Client, athlete);

        // Act
        (await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/reject")).EnsureSuccessStatusCode();

        // Assert
        UnseenAnswer answer = (await ReadAsync(user.Client)).Answers.ShouldHaveSingleItem();
        answer.Kind.ShouldBe(UnseenAnswerKind.ClaimRejected);
        answer.AthleteSlug.ShouldBe(athlete);
    }

    [Fact]
    public async Task UndoneClaim_IsNoAnswer()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        ClaimTestUser user = await CreateUserAsync();
        int claimId = await AthleteClaimTestApi.LinkAsync(_admin, user, athlete);

        // Act
        (await AthleteClaimTestApi.PostAsync(_admin, $"/claims/{claimId}/undo")).EnsureSuccessStatusCode();

        // Assert
        (await ReadAsync(user.Client)).Answers.ShouldBeEmpty();
    }

    [Fact]
    public async Task ApprovedRequest_IsARegisteredAnswer_WithClassAndOwnAthlete()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        Lifter lifter = await CreateLinkedLifterAsync(club.ClubId);
        Request request = await RequestAsync(lifter, meet);

        // Act
        await ApproveAsync(club.Admin.Client, meet, request);

        // Assert
        UnseenAnswer answer = (await ReadAsync(lifter.User.Client)).Answers.ShouldHaveSingleItem();
        answer.Kind.ShouldBe(UnseenAnswerKind.Registered);
        answer.MeetSlug.ShouldBe(meet);
        answer.StartDate.ShouldBe(NominationTestApi.Today.AddDays(30));
        answer.AgeCategory.ShouldBe("Opinn flokkur");
        answer.WeightCategory.ShouldNotBeNullOrEmpty();
        answer.AthleteSlug.ShouldBe(lifter.Athlete);
    }

    [Fact]
    public async Task RegistrationByTheClub_IsARegisteredAnswer()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        Lifter lifter = await CreateLinkedLifterAsync(club.ClubId);

        // Act
        await NominationTestApi.RegisterAsync(club.Admin.Client, meet, lifter.Athlete);

        // Assert
        (await ReadAsync(lifter.User.Client)).Answers.ShouldHaveSingleItem().Kind.ShouldBe(UnseenAnswerKind.Registered);
    }

    [Fact]
    public async Task DeclinedRequest_IsAnAnswer_WithTheReason()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        Lifter lifter = await CreateLinkedLifterAsync(club.ClubId);
        Request request = await RequestAsync(lifter, meet);

        // Act
        await DeclineAsync(club.Admin.Client, meet, request.NominationId, "Liðið er fullt");

        // Assert
        UnseenAnswer answer = (await ReadAsync(lifter.User.Client)).Answers.ShouldHaveSingleItem();
        answer.Kind.ShouldBe(UnseenAnswerKind.Declined);
        answer.Reason.ShouldBe("Liðið er fullt");
    }

    [Fact]
    public async Task LapsedRequest_IsAnAnswer_WithTheLastDayToAnswer()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 30);
        Lifter lifter = await CreateLinkedLifterAsync(club.ClubId);
        await RequestAsync(lifter, meet);
        DateOnly answerBy = NominationTestApi.Today.AddDays(30 - RegistrationDeadlines.RegistrationClosesDaysBefore);
        ManualTimeProvider clock = new();

        // Act
        clock.Advance(TimeSpan.FromDays(30 - RegistrationDeadlines.RegistrationClosesDaysBefore + 1));

        // Assert
        await using WebApplicationFactory<Program> later = fixture.Factory!.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        using HttpClient client = later.CreateClient();
        client.DefaultRequestHeaders.Authorization = lifter.User.Client.DefaultRequestHeaders.Authorization;
        UnseenAnswer answer = (await ReadAsync(client)).Answers.ShouldHaveSingleItem();
        answer.Kind.ShouldBe(UnseenAnswerKind.Lapsed);
        answer.AnswerBy.ShouldBe(answerBy);
    }

    [Fact]
    public async Task RegistrationRemovedByKraft_IsAnAnswer_WithTheReason()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        Lifter lifter = await CreateLinkedLifterAsync(club.ClubId);
        int nominationId = await NominationTestApi.RegisterAsync(club.Admin.Client, meet, lifter.Athlete);

        // Act
        (await NominationTestApi.RemoveAsync(_admin, meet, nominationId, "Ekki greitt")).EnsureSuccessStatusCode();

        // Assert
        UnseenAnswer answer = (await ReadAsync(lifter.User.Client)).Answers.ShouldHaveSingleItem();
        answer.Kind.ShouldBe(UnseenAnswerKind.RemovedByKraft);
        answer.Reason.ShouldBe("Ekki greitt");
    }

    [Fact]
    public async Task RegistrationWithdrawnByTheClub_IsAnAnswer()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        Lifter lifter = await CreateLinkedLifterAsync(club.ClubId);
        int nominationId = await NominationTestApi.RegisterAsync(club.Admin.Client, meet, lifter.Athlete);

        // Act
        (await NominationTestApi.DeleteAsync(club.Admin.Client, meet, nominationId)).EnsureSuccessStatusCode();

        // Assert
        (await ReadAsync(lifter.User.Client)).Answers.ShouldHaveSingleItem().Kind.ShouldBe(UnseenAnswerKind.WithdrawnByClub);
    }

    [Fact]
    public async Task RegistrationForAMeetThatHasEnded_IsNoAnswer()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        Lifter lifter = await CreateLinkedLifterAsync(club.ClubId);
        await NominationTestApi.RegisterAsync(club.Admin.Client, meet, lifter.Athlete);

        // Act
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: -2);

        // Assert
        (await ReadAsync(lifter.User.Client)).Answers.ShouldBeEmpty();
    }

    [Fact]
    public async Task SeveralAnswersForOneMeet_GiveOnlyTheCurrentOne()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        Lifter lifter = await CreateLinkedLifterAsync(club.ClubId);
        Request declined = await RequestAsync(lifter, meet);
        await DeclineAsync(club.Admin.Client, meet, declined.NominationId, null);
        Request approved = await RequestAsync(lifter, meet);

        // Act
        await ApproveAsync(club.Admin.Client, meet, approved);

        // Assert
        (await ReadAsync(lifter.User.Client)).Answers.ShouldHaveSingleItem().Kind.ShouldBe(UnseenAnswerKind.Registered);
    }

    [Fact]
    public async Task OwnAction_IsNoAnswer()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, club.ClubId);
        await AthleteClaimTestApi.LinkAsync(_admin, club.Admin, athlete);
        await MarkSeenAsync(club.Admin.Client);

        // Act
        await NominationTestApi.RegisterAsync(club.Admin.Client, meet, athlete);

        // Assert
        (await ReadAsync(club.Admin.Client)).Answers.ShouldBeEmpty();
    }

    [Fact]
    public async Task ClubAdminWhoIsALifter_GetsTheClubNumberAndTheAnswers()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, club.ClubId);

        // Act
        await AthleteClaimTestApi.LinkAsync(_admin, club.Admin, athlete);

        // Assert
        WaitingRequestCounts counts = await ReadAsync(club.Admin.Client);
        counts.Club.ShouldNotBeNull();
        counts.Answers.ShouldHaveSingleItem().Kind.ShouldBe(UnseenAnswerKind.ClaimApproved);
    }

    [Fact]
    public async Task AnswersAreNewestFirst()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        Lifter lifter = await CreateLinkedLifterAsync(club.ClubId, markSeen: false);

        // Act
        await NominationTestApi.RegisterAsync(club.Admin.Client, meet, lifter.Athlete);

        // Assert
        (await ReadAsync(lifter.User.Client)).Answers.Select(a => a.Kind).ShouldBe([UnseenAnswerKind.Registered, UnseenAnswerKind.ClaimApproved]);
    }

    [Fact]
    public async Task MarkingSeen_ReturnsNoContent_AndClearsTheAnswers()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        Lifter lifter = await CreateLinkedLifterAsync(club.ClubId);
        await NominationTestApi.RegisterAsync(club.Admin.Client, meet, lifter.Athlete);

        // Act
        HttpResponseMessage response = await lifter.User.Client.PostAsync(SeenPath, null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(lifter.User.Client)).Answers.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnswerAfterMarkingSeen_IsUnseenAgain()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        Lifter lifter = await CreateLinkedLifterAsync(club.ClubId);
        Request request = await RequestAsync(lifter, meet);
        await DeclineAsync(club.Admin.Client, meet, request.NominationId, null);
        await MarkSeenAsync(lifter.User.Client);

        // Act
        await NominationTestApi.RegisterAsync(club.Admin.Client, meet, lifter.Athlete);

        // Assert
        (await ReadAsync(lifter.User.Client)).Answers.ShouldHaveSingleItem().Kind.ShouldBe(UnseenAnswerKind.Registered);
    }

    [Fact]
    public async Task MarkingSeen_DoesNotChangeWhoLastEditedTheUser()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        (DateTime ModifiedOn, string ModifiedBy, DateTime AnswersSeenOn) before = await ReadUserAsync(user.UserId);

        // Act
        await MarkSeenAsync(user.Client);

        // Assert
        (DateTime ModifiedOn, string ModifiedBy, DateTime AnswersSeenOn) after = await ReadUserAsync(user.UserId);
        after.AnswersSeenOn.ShouldBeGreaterThan(before.AnswersSeenOn);
        after.ModifiedOn.ShouldBe(before.ModifiedOn);
        after.ModifiedBy.ShouldBe(before.ModifiedBy);
    }

    private static async Task<WaitingRequestCounts> ReadAsync(HttpClient client)
    {
        HttpResponseMessage response = await client.GetAsync(Path, CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<WaitingRequestCounts>(CancellationToken.None))!;
    }

    private static async Task MarkSeenAsync(HttpClient client)
    {
        HttpResponseMessage response = await client.PostAsync(SeenPath, null, CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private static async Task ApproveAsync(HttpClient client, string meet, Request request)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(
            $"/meets/{meet}/nominations/{request.NominationId}/approval",
            new ApproveNominationRequestCommand("open", request.WeightCategoryId, "open", request.WeightCategoryId),
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    private static async Task DeclineAsync(HttpClient client, string meet, int nominationId, string? reason)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(
            $"/meets/{meet}/nominations/{nominationId}/decline",
            new DeclineNominationRequestCommand(reason),
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    private async Task<(DateTime ModifiedOn, string ModifiedBy, DateTime AnswersSeenOn)> ReadUserAsync(int userId)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        User user = await dbContext.Set<User>().AsNoTracking().SingleAsync(u => u.UserId == userId, CancellationToken.None);
        return (user.ModifiedOn, user.ModifiedBy, user.AnswersSeenOn);
    }

    private async Task<Request> RequestAsync(Lifter lifter, string meet)
    {
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter.Athlete);
        HttpResponseMessage response = await lifter.User.Client.PostAsJsonAsync(
            $"/meets/{meet}/nominations/requests",
            new RequestNominationCommand("open", weightCategoryId),
            CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        int nominationId = (await response.Content.ReadFromJsonAsync<CreatedNomination>(CancellationToken.None))!.NominationId;
        return new Request(nominationId, weightCategoryId);
    }

    // A lifter of the club linked to a user who, unless told otherwise, has already seen the approved claim.
    private async Task<Lifter> CreateLinkedLifterAsync(int clubId, bool markSeen = true)
    {
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, athlete);

        if (markSeen)
        {
            await MarkSeenAsync(user.Client);
        }

        return new Lifter(user, athlete);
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
        return new Club(clubId, clubAdmin);
    }

    private sealed record class Club(int ClubId, ClaimTestUser Admin);

    private sealed record class Lifter(ClaimTestUser User, string Athlete);

    private sealed record class Request(int NominationId, int WeightCategoryId);
}
