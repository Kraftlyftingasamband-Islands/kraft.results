using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Features.Users.GetMyWaitingRequestsStream;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

// The live waiting-request numbers. Saves made through one test host signal only the streams open on that host,
// so a stream on a host with a manual clock changes only through its periodic recount.
[Collection(nameof(NominationsCollection))]
public sealed class GetMyWaitingRequestsStreamTests(CollectionFixture fixture) : IAsyncDisposable
{
    private const string Path = "/users/me/waiting-requests/stream";

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly List<ClaimTestUser> _users = [];
    private readonly List<IAsyncDisposable> _disposables = [];
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(60));

    public async ValueTask DisposeAsync()
    {
        foreach (IAsyncDisposable disposable in Enumerable.Reverse(_disposables))
        {
            await disposable.DisposeAsync();
        }

        _admin.Dispose();

        foreach (ClaimTestUser user in _users)
        {
            user.Client.Dispose();
        }

        _timeout.Dispose();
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
    public async Task AnswersEventStream_WithTheCurrentNumbersAtOnce()
    {
        // Arrange
        ClubTestAdmin club = await CreateClubWithAdminAsync();
        await RequestClaimAsync(club.ClubId);

        // Act
        EventStream stream = await OpenAsync(club.Admin.Client);

        // Assert
        stream.ContentType.ShouldBe("text/event-stream");
        (await stream.NextAsync()).ShouldHaveNumbers(new WaitingRequestCount(1, null), null);
    }

    [Fact]
    public async Task SendsNeitherNumber_ForUserWhoIsNoKindOfAdmin()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();

        // Act
        EventStream stream = await OpenAsync(user.Client);

        // Assert
        (await stream.NextAsync()).ShouldHaveNumbers(null, null);
    }

    [Fact]
    public async Task SendsNewNumbers_WhenAClaimArrives()
    {
        // Arrange
        ClubTestAdmin club = await CreateClubWithAdminAsync();
        EventStream stream = await OpenAsync(club.Admin.Client);
        (await stream.NextAsync()).ShouldHaveNumbers(new WaitingRequestCount(0, null), null);

        // Act
        await RequestClaimAsync(club.ClubId);

        // Assert
        (await stream.NextAsync()).ShouldHaveNumbers(new WaitingRequestCount(1, null), null);
    }

    [Fact]
    public async Task SendsNewNumbers_WhenARegistrationRequestArrives()
    {
        // Arrange
        ClubTestAdmin club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 30);
        RequestReady request = await PrepareRequestAsync(club.ClubId, meet);
        EventStream stream = await OpenAsync(club.Admin.Client);
        (await stream.NextAsync()).ShouldHaveNumbers(new WaitingRequestCount(0, null), null);

        // Act
        await request.SendAsync();

        // Assert
        (await stream.NextAsync()).ShouldHaveNumbers(
            new WaitingRequestCount(1, NominationTestApi.Today.AddDays(30 - RegistrationDeadlines.RegistrationClosesDaysBefore)),
            null);
    }

    [Fact]
    public async Task SendsAnEvent_WhenWhatWaitsChangesButTheNumberDoesNot()
    {
        // Arrange
        ClubTestAdmin club = await CreateClubWithAdminAsync();
        int answered = await RequestClaimAsync(club.ClubId);
        EventStream stream = await OpenAsync(club.Admin.Client);
        WaitingRequestCounts first = (await stream.NextAsync())!;
        first.ShouldHaveNumbers(new WaitingRequestCount(1, null), null);

        // Act
        await RequestClaimAsync(club.ClubId);
        await AthleteClaimTestApi.ApproveAsync(_admin, answered);

        // Assert
        WaitingRequestCounts? next = await stream.NextAsync();

        // The two saves may be counted apart, the first one then showing two waiting.
        while (next?.Club?.Count == 2)
        {
            next = await stream.NextAsync();
        }

        next.ShouldNotBeNull();
        next.ShouldHaveNumbers(new WaitingRequestCount(1, null), null);
        next.Revision.ShouldNotBe(first.Revision);
    }

    [Fact]
    public async Task SendsTheAnswer_WhenTheClubRegistersTheLifter()
    {
        // Arrange
        ClubTestAdmin club = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, club.ClubId);
        ClaimTestUser lifter = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, lifter, athlete);
        (await lifter.Client.PostAsync("/users/me/answers-seen", null, CancellationToken.None)).EnsureSuccessStatusCode();
        EventStream stream = await OpenAsync(lifter.Client);
        (await stream.NextAsync())!.Answers.ShouldBeEmpty();

        // Act
        await NominationTestApi.RegisterAsync(club.Admin.Client, meet, athlete);

        // Assert
        (await stream.NextAsync())!.Answers.ShouldHaveSingleItem().Kind.ShouldBe(UnseenAnswerKind.Registered);
    }

    [Fact]
    public async Task ClearsTheAnswers_WhenMarkedSeenOnAnotherDevice()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        ClaimTestUser lifter = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, lifter, athlete);
        EventStream stream = await OpenAsync(lifter.Client);
        (await stream.NextAsync())!.Answers.ShouldHaveSingleItem();
        using HttpClient otherDevice = fixture.Factory!.CreateClient();
        otherDevice.DefaultRequestHeaders.Authorization = lifter.Client.DefaultRequestHeaders.Authorization;

        // Act
        (await otherDevice.PostAsync("/users/me/answers-seen", null, CancellationToken.None)).EnsureSuccessStatusCode();

        // Assert
        (await stream.NextAsync())!.Answers.ShouldBeEmpty();
    }

    [Fact]
    public async Task SendsNewNumbers_OnThePeriodicRecount()
    {
        // Arrange
        ClubTestAdmin club = await CreateClubWithAdminAsync();
        ManualTimeProvider clock = new();
        EventStream stream = await OpenAsync(CreateClientWithClock(clock, club.Admin.Client));
        (await stream.NextAsync()).ShouldHaveNumbers(new WaitingRequestCount(0, null), null);
        await RequestClaimAsync(club.ClubId);
        await WaitForRecountTimerAsync(clock, timers: 2);

        // Act
        clock.Advance(GetMyWaitingRequestsStreamHandler.RecountInterval);

        // Assert
        (await stream.NextAsync()).ShouldHaveNumbers(new WaitingRequestCount(1, null), null);
    }

    [Fact]
    public async Task Recount_ReadsClubAdminRightsFromTheDatabase()
    {
        // Arrange
        ClubTestAdmin club = await CreateClubWithAdminAsync();
        ManualTimeProvider clock = new();
        EventStream stream = await OpenAsync(CreateClientWithClock(clock, club.Admin.Client));
        (await stream.NextAsync()).ShouldHaveNumbers(new WaitingRequestCount(0, null), null);
        (await ClubAdminTestApi.ChangeAsync(_admin, club.Admin.UserId, null, confirmed: true)).EnsureSuccessStatusCode();
        await WaitForRecountTimerAsync(clock, timers: 2);

        // Act
        clock.Advance(GetMyWaitingRequestsStreamHandler.RecountInterval);

        // Assert
        (await stream.NextAsync()).ShouldHaveNumbers(null, null);
    }

    [Fact]
    public async Task Ends_WhenTheTokenExpires()
    {
        // Arrange
        ClubTestAdmin club = await CreateClubWithAdminAsync();
        ManualTimeProvider clock = new();
        EventStream stream = await OpenAsync(CreateClientWithClock(clock, club.Admin.Client));
        await stream.NextAsync();
        await WaitForRecountTimerAsync(clock, timers: 2);

        // Act
        clock.Advance(TimeSpan.FromMinutes(61));

        // Assert
        (await stream.NextAsync()).ShouldBeNull();
    }

    private static async Task WaitForRecountTimerAsync(ManualTimeProvider clock, int timers)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));

        while (clock.ActiveTimerCount < timers)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    private HttpClient CreateClientWithClock(ManualTimeProvider clock, HttpClient signedIn)
    {
        WebApplicationFactory<Program> factory = fixture.Factory!.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        _disposables.Add(factory);

        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = signedIn.DefaultRequestHeaders.Authorization;
        _disposables.Add(new DisposeAction(client.Dispose));
        return client;
    }

    private async Task<EventStream> OpenAsync(HttpClient client)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, Path);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _timeout.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        Stream body = await response.Content.ReadAsStreamAsync(_timeout.Token);
        IAsyncEnumerator<SseItem<WaitingRequestCounts?>> events = SseParser
            .Create(body, (_, data) => JsonSerializer.Deserialize<WaitingRequestCounts>(data, JsonSerializerOptions.Web))
            .EnumerateAsync(_timeout.Token)
            .GetAsyncEnumerator(_timeout.Token);

        EventStream stream = new(response, events);
        _disposables.Add(stream);
        return stream;
    }

    // A lifter of the club, linked to a user, ready to ask to be registered for the meet.
    private async Task<RequestReady> PrepareRequestAsync(int clubId, string meet)
    {
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        ClaimTestUser lifter = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, lifter, athlete);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, athlete);

        return new RequestReady(async () =>
        {
            HttpResponseMessage response = await lifter.Client.PostAsJsonAsync(
                $"/meets/{meet}/nominations/requests",
                new RequestNominationCommand("open", weightCategoryId),
                CancellationToken.None);
            response.StatusCode.ShouldBe(HttpStatusCode.Created);
        });
    }

    // A user asks to be linked to an athlete of the club, through the same host as the club admin's stream.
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

    private async Task<ClubTestAdmin> CreateClubWithAdminAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser clubAdmin = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);
        return new ClubTestAdmin(clubId, clubAdmin);
    }

    private sealed record class ClubTestAdmin(int ClubId, ClaimTestUser Admin);

    private sealed record class RequestReady(Func<Task> SendAsync);

    private sealed class DisposeAction(Action dispose) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class EventStream(HttpResponseMessage response, IAsyncEnumerator<SseItem<WaitingRequestCounts?>> events) : IAsyncDisposable
    {
        public string? ContentType => response.Content.Headers.ContentType?.MediaType;

        // Null when the server ended the stream.
        public async Task<WaitingRequestCounts?> NextAsync() =>
            await events.MoveNextAsync() ? events.Current.Data : null;

        public async ValueTask DisposeAsync()
        {
            await events.DisposeAsync();
            response.Dispose();
        }
    }
}
