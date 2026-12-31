using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

[Collection(nameof(NominationsCollection))]
public sealed class LivePlatformTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _operator = fixture.Factory!.CreateClient();
    private readonly HttpClient _anonymous = fixture.Factory!.CreateClient();

    public async ValueTask InitializeAsync()
    {
        HttpResponseMessage login = await _operator.PostAsJsonAsync(
            "/users/login",
            new LoginCommand(TestSeedConstants.MeetOperatorUser.Username, TestSeedConstants.MeetOperatorUser.Password),
            CancellationToken.None);
        login.EnsureSuccessStatusCode();
        AuthenticatedResponse? token = await login.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
        _operator.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
    }

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _operator.Dispose();
        _anonymous.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Order_RunsEachGroupsThreeRoundsOfALift_BeforeTheNextGroup_ThroughEveryLift()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);
        List<(int Group, Discipline Discipline, short Round, int Lifter)> seen = [];

        // Act
        for (int i = 0; i < 18; i++)
        {
            PlatformState state = await ReadAsync(meet);
            PlatformLifter current = state.Current.ShouldNotBeNull();
            seen.Add((state.Position!.GroupNumber, state.Position.Discipline, state.Position.Round, current.ParticipationId));
            (await MarkAsync(meet, state, good: true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        PlatformState finished = await ReadAsync(meet);

        // Assert
        List<(int, Discipline, short, int)> expected = [];
        foreach (Discipline discipline in new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift })
        {
            for (int group = 0; group < 2; group++)
            {
                for (short round = 1; round <= 3; round++)
                {
                    expected.Add((group + 1, discipline, round, lifters[group].ParticipationId));
                }
            }
        }

        seen.ShouldBe(expected);
        finished.Position.ShouldBeNull();
        finished.Current.ShouldBeNull();
    }

    [Fact]
    public async Task Order_PutsTheLowerLotNumberFirst_WhenWeightsTie()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [100m, 60m, 120m]], groups: 1);
        await CorrectLotAsync(meet, lifters[0], 2);
        await CorrectLotAsync(meet, lifters[1], 1);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        state.Next.ShouldHaveSingleItem().ParticipationId.ShouldBe(lifters[0].ParticipationId);
    }

    [Fact]
    public async Task Mark_RecordsTheWeightIpfGives_WhenNoWeightWasHandedIn()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[101m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        PlatformState second = await ReadAsync(meet);

        // Act
        HttpResponseMessage response = await MarkAsync(meet, second, good: false);

        // Assert
        second.Current!.Weight.ShouldBe(105m);
        second.Current.IsWeightGiven.ShouldBeTrue();
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Attempt attempt = await AttemptAsync(lifters[0].ParticipationId, Discipline.Squat, 2);
        attempt.Weight.ShouldBe(105m);
        attempt.Good.ShouldBeFalse();
        attempt.JudgedAt.ShouldNotBeNull();
        PlatformState third = await ReadAsync(meet);
        third.Current!.Weight.ShouldBe(105m);
        third.Table.ShouldHaveSingleItem().Attempts[1].ShouldBe(new PlatformAttemptCell(2, 105m, false));
    }

    [Fact]
    public async Task Mark_UpdatesTheParticipationsBestLift_AsTypedResultsDo()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Assert
        using IServiceScope scope = fixture.Factory!.Services.CreateScope();
        ResultsDbContext db = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        decimal squat = await db.Set<Participation>()
            .Where(p => p.ParticipationId == lifters[0].ParticipationId)
            .Select(p => p.Squat)
            .SingleAsync(CancellationToken.None);
        squat.ShouldBe(100m);
    }

    [Fact]
    public async Task RequestWeight_ReordersTheRound_UnlessTheBarIsReadyForTheCurrentLifter()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        PlatformState before = await ReadAsync(meet);
        (await PostAsync(meet, "bar-ready", Slot(before))).EnsureSuccessStatusCode();

        // Act
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 120m, Confirmed: true))).EnsureSuccessStatusCode();
        PlatformState locked = await ReadAsync(meet);

        // Assert
        before.Current!.ParticipationId.ShouldBe(lifters[0].ParticipationId);
        locked.Current!.ParticipationId.ShouldBe(lifters[0].ParticipationId);
        locked.Current.Weight.ShouldBe(120m);
        locked.Clock.ShouldNotBeNull().StoppedAt.ShouldBeNull();
    }

    [Fact]
    public async Task RequestWeight_ReordersTheRoundAtOnce_WithoutTheLock()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);

        // Act
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 120m))).EnsureSuccessStatusCode();
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
    }

    [Fact]
    public async Task LiftStarted_StopsTheLiftersMinute_AndMarkClearsIt()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        PlatformState state = await ReadAsync(meet);
        (await PostAsync(meet, "bar-ready", Slot(state))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await PostAsync(meet, "lift-started", Slot(state));
        PlatformState started = await ReadAsync(meet);
        (await MarkAsync(meet, started, good: true)).EnsureSuccessStatusCode();
        PlatformState marked = await ReadAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        AttemptClock clock = started.Clock.ShouldNotBeNull();
        clock.StoppedAt.ShouldNotBeNull();
        marked.Clock.ShouldBeNull();
    }

    [Fact]
    public async Task LiftStarted_ReturnsConflict_BeforeTheBarIsReady()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        HttpResponseMessage response = await PostAsync(meet, "lift-started", Slot(await ReadAsync(meet)));

        // Assert
        await ShouldBeAsync(response, HttpStatusCode.Conflict, ErrorCodes.PlatformsBarNotReady);
    }

    [Fact]
    public async Task Mark_ReturnsConflict_AndSavesNothing_ForALifterWhoIsNotCurrent()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);

        // Act
        HttpResponseMessage response = await _operator.PostAsJsonAsync(
            Url(meet, "marks"),
            new MarkLiftCommand(lifters[1].ParticipationId, Discipline.Squat, 1, Good: true),
            CancellationToken.None);

        // Assert
        await ShouldBeAsync(response, HttpStatusCode.Conflict, ErrorCodes.PlatformsNotCurrent);
        (await AttemptCountAsync(lifters[1].ParticipationId)).ShouldBe(0);
    }

    [Fact]
    public async Task Mark_ReturnsConflict_WhenTheSameLiftIsMarkedTwice()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        PlatformState state = await ReadAsync(meet);
        (await MarkAsync(meet, state, good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await MarkAsync(meet, state, good: false);

        // Assert
        await ShouldBeAsync(response, HttpStatusCode.Conflict, ErrorCodes.PlatformsNotCurrent);
        (await AttemptCountAsync(lifters[0].ParticipationId)).ShouldBe(1);
    }

    [Fact]
    public async Task RequestWeight_ReturnsConflict_ForARoundAlreadyMarked()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 110m));

        // Assert
        await ShouldBeAsync(response, HttpStatusCode.Conflict, ErrorCodes.PlatformsRoundAlreadyMarked);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2.5)]
    public async Task RequestWeight_ReturnsBadRequest_ForAWeightNotAboveZero(decimal weight)
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, weight));

        // Assert
        await ShouldBeAsync(response, HttpStatusCode.BadRequest, ErrorCodes.PlatformsWeightMustBePositive);
    }

    [Fact]
    public async Task Order_LeavesOutALifterWithoutAnOpener_UntilOneIsTyped()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], []], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        PlatformState waiting = await ReadAsync(meet);

        // Act
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[1].ParticipationId, Discipline.Squat, 1, 105m))).EnsureSuccessStatusCode();
        PlatformState joined = await ReadAsync(meet);

        // Assert
        waiting.Position!.Round.ShouldBe((short)1);
        waiting.Current.ShouldBeNull();
        waiting.MissingOpeners.ShouldHaveSingleItem().ParticipationId.ShouldBe(lifters[1].ParticipationId);
        joined.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        joined.MissingOpeners.ShouldBeEmpty();
    }

    [Fact]
    public async Task Stream_SendsTheState_OnConnecting_AndAfterAMark()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        using HttpRequestMessage request = new(HttpMethod.Get, Url(meet, "stream"));
        using HttpResponseMessage response = await _operator.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using Stream body = await response.Content.ReadAsStreamAsync(timeout.Token);
        await using IAsyncEnumerator<SseItem<string>> events = SseParser.Create(body).EnumerateAsync(timeout.Token).GetAsyncEnumerator(timeout.Token);
        PlatformState first = await NextStateAsync(events);

        // Act
        (await MarkAsync(meet, first, good: true)).EnsureSuccessStatusCode();
        PlatformState afterMark = await NextStateAsync(events);

        // Assert
        first.Current!.ParticipationId.ShouldBe(lifters[0].ParticipationId);
        afterMark.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        afterMark.PendingWeights.ShouldHaveSingleItem().ParticipationId.ShouldBe(lifters[0].ParticipationId);
    }

    [Fact]
    public async Task Get_ReturnsConflict_OnADayTheMeetIsNotOngoing()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 3);

        // Act
        HttpResponseMessage response = await _operator.GetAsync(Url(meet, string.Empty), CancellationToken.None);

        // Assert
        await ShouldBeAsync(response, HttpStatusCode.Conflict, ErrorCodes.PlatformsMeetNotOngoing);
    }

    [Fact]
    public async Task Get_ReturnsUnauthorized_ForAnAnonymousCaller()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        HttpResponseMessage response = await _anonymous.GetAsync(Url(meet, "stream"), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(2, 6, 10)]
    [InlineData(1, 3, 20)]
    public async Task Wait_IsABreak_FromTheLastLiftOfTheLiftBefore(int groups, int marks, int minutes)
    {
        // Arrange
        decimal[][] openers = [.. Enumerable.Repeat<decimal[]>([100m, 60m, 120m], groups)];
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync(openers, groups);
        await MarkTimesAsync(meet, marks);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        DateTime lastMark = (await AttemptAsync(lifters[^1].ParticipationId, Discipline.Squat, 3)).JudgedAt!.Value;
        PlatformWait wait = state.Wait.ShouldNotBeNull();
        (wait.Kind, wait.Lift, wait.SessionNumber).ShouldBe((PlatformWaitKind.Break, Discipline.Bench, null));
        wait.Until.ShouldBe(lastMark.AddMinutes(minutes));
        wait.OpenersLockAt.ShouldBe(lastMark.AddMinutes(minutes - 3));
    }

    [Fact]
    public async Task Wait_CountsTwentyMinutes_WhenTheSessionsOtherGroupIsEmpty()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifters[0].Slug], null), CancellationToken.None)).EnsureSuccessStatusCode();
        await MarkTimesAsync(meet, 3);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        DateTime lastMark = (await AttemptAsync(lifters[1].ParticipationId, Discipline.Squat, 3)).JudgedAt!.Value;
        state.Wait.ShouldNotBeNull().Until.ShouldBe(lastMark.AddMinutes(20));
    }

    [Fact]
    public async Task Wait_IsNull_BetweenTheGroupsOfALift()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);
        await TypeStartAsync(meet, new TimeOnly(9, 0));
        await MarkTimesAsync(meet, 3);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        state.Wait.ShouldBeNull();
    }

    [Fact]
    public async Task Wait_IsBeforeSession_UntilTheTypedStartOfTheFirstSession()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        DateOnly day = await TypeStartAsync(meet, new TimeOnly(9, 0));

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Wait.ShouldBe(new PlatformWait(
            PlatformWaitKind.BeforeSession,
            Discipline.Squat,
            null,
            day.ToDateTime(new TimeOnly(11, 0)),
            day.ToDateTime(new TimeOnly(10, 57)),
            null,
            false));
    }

    [Fact]
    public async Task Wait_IsBeforeSession_UntilTheSuggestedStartOfALaterSession()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);
        await MoveSecondGroupToItsOwnSessionAsync(meet);
        await TypeStartAsync(meet, new TimeOnly(9, 0));
        await LateSessionTestApi.MarkAtAsync(fixture, _operator, meet, times: 9, LateSessionTestApi.Today(12, 0));
        DateTime suggested = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions[1].StartsAt!.Value;

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        PlatformWait wait = state.Wait.ShouldNotBeNull();
        (wait.Kind, wait.Lift, wait.SessionNumber).ShouldBe((PlatformWaitKind.BeforeSession, Discipline.Squat, 2));
        wait.Until.ShouldBe(suggested);
    }

    [Fact]
    public async Task Wait_IsNull_BeforeASessionWithoutAStart()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Wait.ShouldBeNull();
    }

    [Fact]
    public async Task Wait_IsNull_BeforeASessionOfAnotherDay()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        DateOnly today = NominationTestApi.Today;
        await PreparationTestApi.MoveMeetAsync(_admin, meet, today, today.AddDays(1));
        PreparationSession session = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions[0];
        (await PreparationTestApi.ChangeSessionAsync(_operator, meet, session.SessionId, today.AddDays(1), new TimeOnly(9, 0))).EnsureSuccessStatusCode();

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Wait.ShouldBeNull();
    }

    [Fact]
    public async Task Wait_IsNull_AfterResultsTypedOnTheResultsPage()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);

        for (int round = 1; round <= 3; round++)
        {
            string url = $"/meets/{meetId}/participants/{lifters[0].ParticipationId}/attempts/{(int)Discipline.Squat}/{round}";
            (await _admin.PutAsJsonAsync(url, new RecordAttemptCommand(100m + (round * 5), true), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Position!.Discipline.ShouldBe(Discipline.Bench);
        state.Wait.ShouldBeNull();
    }

    [Theory]
    [InlineData("bar-ready")]
    [InlineData("marks")]
    [InlineData("skips")]
    public async Task Wait_Ends_AndComesBackWhenThatIsUndone(string action)
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        await TypeStartAsync(meet, new TimeOnly(9, 0));
        PlatformState before = await ReadAsync(meet);

        // Act
        HttpResponseMessage response = action == "marks"
            ? await MarkAsync(meet, before, good: true)
            : await PostAsync(meet, action, Slot(before));
        PlatformState ended = await ReadAsync(meet);
        (await LivePlatformTestApi.UndoAsync(_operator, meet)).EnsureSuccessStatusCode();
        PlatformState undone = await ReadAsync(meet);

        // Assert
        response.EnsureSuccessStatusCode();
        ended.Wait.ShouldBeNull();
        undone.Wait.ShouldBe(before.Wait.ShouldNotBeNull());
    }

    [Fact]
    public async Task RequestWeight_Warns_OnlyOnceTheOpenersLockTimeShownHasPassed()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await MarkTimesAsync(meet, 3);
        DateTime lockAt = (await ReadAsync(meet)).Wait.ShouldNotBeNull().OpenersLockAt;
        RequestWeightCommand command = new(lifters[0].ParticipationId, Discipline.Bench, 1, 62.5m);

        // Act
        HttpResponseMessage late = await RequestWeightAtAsync(meet, command, lockAt.AddSeconds(1));
        HttpResponseMessage inTime = await RequestWeightAtAsync(meet, command, lockAt);

        // Assert
        late.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await late.Content.ReadAsStringAsync(CancellationToken.None)).ShouldContain("Of seint að breyta opnun.");
        inTime.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Stream_SendsTheNewWait_WhenTheSessionsStartChanges()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        DateOnly day = await TypeStartAsync(meet, new TimeOnly(9, 0));
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        using HttpRequestMessage request = new(HttpMethod.Get, Url(meet, "stream"));
        using HttpResponseMessage response = await _operator.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using Stream body = await response.Content.ReadAsStreamAsync(timeout.Token);
        await using IAsyncEnumerator<SseItem<string>> events = SseParser.Create(body).EnumerateAsync(timeout.Token).GetAsyncEnumerator(timeout.Token);
        await NextStateAsync(events);

        // Act
        await TypeStartAsync(meet, new TimeOnly(10, 0));
        PlatformState changed = await NextStateAsync(events);

        // Assert
        changed.Wait.ShouldNotBeNull().Until.ShouldBe(day.ToDateTime(new TimeOnly(12, 0)));
    }

    [Fact]
    public async Task Stream_SendsTheState_OnTheFirstWakeUpOfANewDay()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        DateOnly today = NominationTestApi.Today;
        await PreparationTestApi.MoveMeetAsync(_admin, meet, today, today.AddDays(1));
        PreparationSession session = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions[0];
        (await PreparationTestApi.ChangeSessionAsync(_operator, meet, session.SessionId, today.AddDays(1), new TimeOnly(9, 0))).EnsureSuccessStatusCode();
        ManualTimeProvider clock = new();
        clock.Advance(new DateTimeOffset(today.ToDateTime(new TimeOnly(23, 59, 55), DateTimeKind.Utc)) - clock.GetUtcNow());
        await using WebApplicationFactory<Program> factory = FactoryWithClock(clock);
        using HttpClient client = factory.CreateClient();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        using HttpRequestMessage request = new(HttpMethod.Get, Url(meet, "stream"));
        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using Stream body = await response.Content.ReadAsStreamAsync(timeout.Token);
        await using IAsyncEnumerator<SseItem<string>> events = SseParser.Create(body).EnumerateAsync(timeout.Token).GetAsyncEnumerator(timeout.Token);
        PlatformState first = await NextStateAsync(events);

        // Act
        Task<PlatformState> next = NextStateAsync(events);

        while (!next.IsCompleted)
        {
            clock.Advance(TimeSpan.FromSeconds(10));
            await Task.Delay(50, timeout.Token);
        }

        // Assert
        first.Wait.ShouldBeNull();
        (await next).Wait.ShouldNotBeNull().Kind.ShouldBe(PlatformWaitKind.BeforeSession);
    }

    [Fact]
    public async Task State_HasEveryGroupOfTheSession_WithEveryLiftersRoundsInEveryLift()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m], [110m, 70m, 130m]], groups: 2);
        int first = lifters[0].ParticipationId;
        (await _operator.PostAsJsonAsync(Url(meet, "withdrawals"), new ParticipantCommand(lifters[2].ParticipationId), CancellationToken.None)).EnsureSuccessStatusCode();
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        (await PostAsync(meet, "skips", new LiftCommand(first, Discipline.Squat, 2))).EnsureSuccessStatusCode();
        (await RequestWeightAsync(meet, new RequestWeightCommand(first, Discipline.Squat, 3, 110m, Confirmed: true))).EnsureSuccessStatusCode();

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.SessionGroups.Select(g => g.GroupNumber).ShouldBe([1, 2]);
        state.SessionGroups[0].Lifters.Select(l => (l.ParticipationId, l.LotNo, l.Withdrawn))
            .ShouldBe([(first, 100, false), (lifters[2].ParticipationId, 102, true)]);
        state.SessionGroups[1].Lifters.ShouldHaveSingleItem().ParticipationId.ShouldBe(lifters[1].ParticipationId);
        PlatformSessionLifter lifter = state.SessionGroups[0].Lifters[0];
        lifter.Name.ShouldBe(state.Table[0].Name);
        lifter.Settings.ShouldBe(state.Table[0].Settings);
        lifter.Lifts.Select(l => l.Discipline).ShouldBe([Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
        lifter.Lifts[0].Attempts.ShouldBe([new PlatformAttemptCell(1, 100m, true), new PlatformAttemptCell(2, null, null, Skipped: true), new PlatformAttemptCell(3, 110m, null)]);
        lifter.Lifts[1].Attempts.ShouldBe([new PlatformAttemptCell(1, 60m, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)]);
    }

    [Fact]
    public async Task State_LeavesOutAGroupOfAnotherSession()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);
        await MoveSecondGroupToItsOwnSessionAsync(meet);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.SessionGroups.ShouldHaveSingleItem().Lifters.ShouldHaveSingleItem().ParticipationId.ShouldBe(lifters[0].ParticipationId);
    }

    [Fact]
    public async Task State_HasNoSessionGroups_OnceThePlatformIsFinished()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await MarkTimesAsync(meet, 9);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Position.ShouldBeNull();
        state.SessionGroups.ShouldBeEmpty();
    }

    private static string Url(string meet, string action) => $"/meets/{meet}/platforms/1/{action}";

    private static LiftCommand Slot(PlatformState state) =>
        new(state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round);

    private static async Task<PlatformState> NextStateAsync(IAsyncEnumerator<SseItem<string>> events)
    {
        while (await events.MoveNextAsync())
        {
            if (events.Current.EventType == "state")
            {
                return JsonSerializer.Deserialize<PlatformState>(events.Current.Data, JsonSerializerOptions.Web)!;
            }
        }

        throw new InvalidOperationException("The stream ended.");
    }

    private static async Task ShouldBeAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe(code);
    }

    private Task<HttpResponseMessage> PostAsync(string meet, string action, LiftCommand command) =>
        _operator.PostAsJsonAsync(Url(meet, action), command, CancellationToken.None);

    private Task<HttpResponseMessage> MarkAsync(string meet, PlatformState state, bool good) =>
        _operator.PostAsJsonAsync(Url(meet, "marks"), new MarkLiftCommand(state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round, good), CancellationToken.None);

    private Task<HttpResponseMessage> RequestWeightAsync(string meet, RequestWeightCommand command) =>
        _operator.PostAsJsonAsync(Url(meet, "requested-weights"), command, CancellationToken.None);

    private async Task<PlatformState> ReadAsync(string meet)
    {
        HttpResponseMessage response = await _operator.GetAsync(Url(meet, string.Empty), CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PlatformState>(CancellationToken.None))!;
    }

    private async Task CorrectLotAsync(string meet, LiveLifter lifter, int lot) =>
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lots/{lifter.Slug}", new CorrectLotNumberCommand(lot), CancellationToken.None)).EnsureSuccessStatusCode();

    private async Task<Attempt> AttemptAsync(int participationId, Discipline discipline, short round)
    {
        using IServiceScope scope = fixture.Factory!.Services.CreateScope();
        ResultsDbContext db = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await db.Set<Attempt>().AsNoTracking().SingleAsync(a => a.ParticipationId == participationId && a.Discipline == discipline && a.Round == round, CancellationToken.None);
    }

    private async Task<int> AttemptCountAsync(int participationId)
    {
        using IServiceScope scope = fixture.Factory!.Services.CreateScope();
        ResultsDbContext db = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await db.Set<Attempt>().CountAsync(a => a.ParticipationId == participationId, CancellationToken.None);
    }

    private WebApplicationFactory<Program> FactoryWithClock(TimeProvider clock) =>
        fixture.Factory!.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton(clock);
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, options => { });
        }));

    // The same request sent when the API's clock shows the given time.
    private async Task<HttpResponseMessage> RequestWeightAtAsync(string meet, RequestWeightCommand command, DateTime now)
    {
        ManualTimeProvider clock = new();
        clock.Advance(new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)) - clock.GetUtcNow());
        await using WebApplicationFactory<Program> factory = FactoryWithClock(clock);
        using HttpClient client = factory.CreateClient();
        HttpResponseMessage response = await client.PostAsJsonAsync(Url(meet, "requested-weights"), command, CancellationToken.None);
        await response.Content.LoadIntoBufferAsync(CancellationToken.None);
        return response;
    }

    private async Task MarkTimesAsync(string meet, int times)
    {
        for (int i = 0; i < times; i++)
        {
            (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        }
    }

    // Types the weigh-in start of the first session, two hours before lifting starts, and gives its day.
    private async Task<DateOnly> TypeStartAsync(string meet, TimeOnly weighInFrom)
    {
        PreparationSession session = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions[0];
        (await PreparationTestApi.ChangeSessionAsync(_operator, meet, session.SessionId, session.Day, weighInFrom)).EnsureSuccessStatusCode();
        return session.Day;
    }

    private async Task MoveSecondGroupToItsOwnSessionAsync(string meet)
    {
        MeetPreparation preparation = await PreparationTestApi.ReadAsync(_operator, meet);
        PreparationGroup second = preparation.Sessions[0].Groups[1];
        (await PreparationTestApi.ChangeGroupAsync(_operator, meet, second.GroupId, second.PlatformId, null)).EnsureSuccessStatusCode();
    }

    private Task<(string Meet, List<LiveLifter> Lifters)> RunningMeetAsync(decimal[][] openers, int groups) =>
        LivePlatformTestApi.RunningMeetAsync(_admin, _operator, openers, groups);
}
