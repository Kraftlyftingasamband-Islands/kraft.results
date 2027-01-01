using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

// The venue's displays read a platform by its display key, without a login, until the meet's last day has passed.
[Collection(nameof(NominationsCollection))]
public sealed class DisplayTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _operator = fixture.Factory!.CreateClient();
    private readonly HttpClient _anonymous = fixture.Factory!.CreateClient();
    private readonly HttpClient _nonOperator = fixture.CreateNonAdminAuthorizedHttpClient();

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
        _nonOperator.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task GetMeetDisplays_ReturnsAKeyOf256BitsPerPlatform_ForAMeetOperator()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);

        // Act
        HttpResponseMessage response = await _operator.GetAsync($"/meets/{meet}/displays", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        MeetDisplayLink link = (await response.Content.ReadFromJsonAsync<List<MeetDisplayLink>>(CancellationToken.None))!.ShouldHaveSingleItem();
        link.PlatformNumber.ShouldBe(1);
        System.Buffers.Text.Base64Url.DecodeFromChars(link.Key).Length.ShouldBe(32);
    }

    [Fact]
    public async Task GetMeetDisplays_ReturnsUnauthorized_ForAnAnonymousCaller()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);

        // Act
        HttpResponseMessage response = await _anonymous.GetAsync($"/meets/{meet}/displays", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetMeetDisplays_ReturnsForbiddenWithoutTheKey_ForASignedInUserWhoIsNotAMeetOperator()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);

        // Act
        HttpResponseMessage response = await _nonOperator.GetAsync($"/meets/{meet}/displays", CancellationToken.None);

        // Assert
        string body = await ShouldBeForbiddenAsync(response);
        body.ShouldNotContain(key);
    }

    [Fact]
    public async Task MeetDetails_NeverContainsTheKey()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);

        // Act
        string details = await _admin.GetStringAsync($"/meets/{meet}", CancellationToken.None);

        // Assert
        details.ShouldNotContain(key);
    }

    [Fact]
    public async Task Get_ReturnsTheCurrentLifterWaitingAndTheNext_WithoutALogin()
    {
        // Arrange
        (string meet, List<LiveLifter> _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]]);
        string key = await KeyAsync(meet);

        // Act
        HttpResponseMessage response = await _anonymous.GetAsync($"/displays/{key}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        DisplayState state = (await response.Content.ReadFromJsonAsync<DisplayState>(CancellationToken.None))!;
        state.PlatformNumber.ShouldBe(1);
        state.IsWaiting.ShouldBeTrue();
        state.Clock.ShouldBeNull();
        state.LastMark.ShouldBeNull();
        DisplayLifter current = state.Current.ShouldNotBeNull();
        current.Weight.ShouldBe(100m);
        current.Club.ShouldNotBeNullOrWhiteSpace();
        current.IsRecordAttempt.ShouldBeFalse();
        current.Attempts.Select(a => (a.Round, a.Good, a.IsCurrent)).ShouldBe([(1, null, true), (2, null, false), (3, null, false)]);
        state.Next.ShouldNotBeNull().Weight.ShouldBe(110m);
    }

    [Fact]
    public async Task Get_AfterAMark_ShowsTheMarkAndTheNextLifterNoLongerWaiting()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        DisplayState before = await ReadAsync(key);
        await MarkCurrentAsync(meet, good: false);

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        DisplayMark mark = state.LastMark.ShouldNotBeNull();
        mark.Good.ShouldBeFalse();
        mark.Lifter.Name.ShouldBe(before.Current!.Name);
        mark.Lifter.Attempts.Select(a => a.Good).ShouldBe([false, null, null]);
        state.IsWaiting.ShouldBeFalse();
        state.Current!.Name.ShouldBe(before.Next!.Name);
        state.Current.Weight.ShouldBe(110m);

        // The failed lifter repeats 100 kg in round 2 by the weight IPF gives.
        state.Next.ShouldNotBeNull().Name.ShouldBe(before.Current.Name);
        state.Next.Weight.ShouldBe(100m);
    }

    [Fact]
    public async Task Get_CarriesTheCurrentLiftAndItsRackSettings()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        RackSettings settings = new(14, SquatRackPosition.LeftIn, "Þarf aðstoð", 7, 3, 10, null);
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, settings, RackTestApi.All))).EnsureSuccessStatusCode();

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        DisplayLifter current = state.Current.ShouldNotBeNull();
        current.Discipline.ShouldBe(Discipline.Squat);
        current.Settings.ShouldBe(settings);
    }

    [Fact]
    public async Task Get_ReadsAStoredPositionOfOneAsStraight()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        int participationId = lifters[0].ParticipationId;

        // A position stored as the number 1 before the enum value was renamed, as the database holds it.
        await fixture.ExecuteSqlAsync(
            $"UPDATE Participations SET SquatRackHeight = 12, SquatRackPosition = 1 WHERE ParticipationId = {participationId}");

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        RackSettings settings = state.Current.ShouldNotBeNull().Settings;
        settings.SquatRackPosition.ShouldBe(SquatRackPosition.Straight);
        settings.SquatRackHeight.ShouldBe(12);
    }

    [Fact]
    public async Task Get_ListsTheNextTwoLifters_IntoTheNextRound()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        RackSettings settings = RackSettings.None with { SquatRackHeight = 9 };
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[1].ParticipationId, settings, RackTestApi.All))).EnsureSuccessStatusCode();

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        string first = state.Current.ShouldNotBeNull().Name;
        state.Upcoming.Count.ShouldBe(2);
        DisplayUpcomingLifter next = state.Upcoming[0];
        next.Name.ShouldBe(state.Next.ShouldNotBeNull().Name);
        next.Weight.ShouldBe(110m);
        next.Discipline.ShouldBe(Discipline.Squat);
        next.Settings.ShouldBe(settings);
        DisplayUpcomingLifter after = state.Upcoming[1];
        after.Name.ShouldBe(first);
        after.Discipline.ShouldBe(Discipline.Squat);
        after.Settings.ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task Get_ListsTheSameLifterTwice_WhenTheyAreAloneOnThePlatform()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        string name = state.Current.ShouldNotBeNull().Name;
        state.Upcoming.Select(u => (u.Name, u.Discipline)).ShouldBe([(name, Discipline.Squat), (name, Discipline.Squat)]);
    }

    [Fact]
    public async Task Stream_SendsTheNewSettings_AfterARackCorrection()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        await using DisplayStream stream = await DisplayStream.OpenAsync(_anonymous, key);
        (await stream.NextAsync()).ShouldNotBeNull();
        RackSettings settings = RackSettings.None with { SquatRackHeight = 16, SquatRackPosition = SquatRackPosition.Straight };

        // Act
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, settings, RackTestApi.All))).EnsureSuccessStatusCode();
        DisplayState? state = await stream.NextAsync();

        // Assert
        state.ShouldNotBeNull().Current.ShouldNotBeNull().Settings.ShouldBe(settings);
    }

    [Fact]
    public async Task Stream_SendsNoLiftOff_ForTheCurrentAndAnUpcomingLifter_AfterARackCorrection()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        await using DisplayStream stream = await DisplayStream.OpenAsync(_anonymous, key);
        DisplayState before = (await stream.NextAsync()).ShouldNotBeNull();

        // Act
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, RackSettings.None with { BenchLiftOff = false }, RackTestApi.All))).EnsureSuccessStatusCode();
        DisplayState after = (await stream.NextAsync()).ShouldNotBeNull();

        // Assert
        before.Current.ShouldNotBeNull().Settings.BenchLiftOff.ShouldBeTrue();
        after.Current.ShouldNotBeNull().Settings.BenchLiftOff.ShouldBeFalse();
        after.Upcoming[0].Settings.BenchLiftOff.ShouldBeFalse();
    }

    [Fact]
    public async Task Stream_SendsTheNewWeightAndOrder_AfterAWeightIsHandedIn()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        await using DisplayStream stream = await DisplayStream.OpenAsync(_anonymous, key);
        DisplayState before = (await stream.NextAsync()).ShouldNotBeNull();
        RequestWeightCommand command = new(lifters[0].ParticipationId, Discipline.Squat, 1, 115m);

        // Act
        (await PostAsync(meet, "requested-weights", command)).EnsureSuccessStatusCode();
        DisplayState? state = await stream.NextAsync();

        // Assert
        state.ShouldNotBeNull().Current.ShouldNotBeNull().Name.ShouldBe(before.Upcoming[0].Name);
        state.Upcoming[0].Name.ShouldBe(before.Current!.Name);
        state.Upcoming[0].Weight.ShouldBe(115m);
    }

    [Fact]
    public async Task Get_ReturnsNotFound_ForAnUnknownKey()
    {
        // Act
        HttpResponseMessage response = await _anonymous.GetAsync("/displays/" + new string('A', 43), CancellationToken.None);

        // Assert
        await ShouldBeNotFoundAsync(response);
    }

    [Fact]
    public async Task Get_ReturnsNotFound_AfterTheMeetsLastDay()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: -1);

        // Act
        HttpResponseMessage response = await _anonymous.GetAsync($"/displays/{key}", CancellationToken.None);
        List<MeetDisplayLink> links = (await _admin.GetFromJsonAsync<List<MeetDisplayLink>>($"/meets/{meet}/displays", CancellationToken.None))!;

        // Assert
        await ShouldBeNotFoundAsync(response);
        links.ShouldBeEmpty();
    }

    [Fact]
    public async Task Get_WorksBeforeTheMeet()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 2);

        // Act
        HttpResponseMessage response = await _anonymous.GetAsync($"/displays/{key}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Renewal_ReplacesTheKey_SoTheOldOneAnswersNotFound()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string old = await KeyAsync(meet);

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/platforms/1/display-key/renewal", null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        MeetDisplayLink renewed = (await response.Content.ReadFromJsonAsync<MeetDisplayLink>(CancellationToken.None))!;
        renewed.Key.ShouldNotBe(old);
        (await KeyAsync(meet)).ShouldBe(renewed.Key);
        await ShouldBeNotFoundAsync(await _anonymous.GetAsync($"/displays/{old}", CancellationToken.None));
        (await _anonymous.GetAsync($"/displays/{renewed.Key}", CancellationToken.None)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Renewal_ReturnsUnauthorized_ForAnAnonymousCaller()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);

        // Act
        HttpResponseMessage response = await _anonymous.PostAsync($"/meets/{meet}/platforms/1/display-key/renewal", null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Renewal_ReturnsForbiddenAndKeepsTheKey_ForASignedInUserWhoIsNotAMeetOperator()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);

        // Act
        HttpResponseMessage response = await _nonOperator.PostAsync($"/meets/{meet}/platforms/1/display-key/renewal", null, CancellationToken.None);

        // Assert
        string body = await ShouldBeForbiddenAsync(response);
        body.ShouldNotContain(key);
        (await KeyAsync(meet)).ShouldBe(key);
    }

    [Fact]
    public async Task Stream_SendsTheState_OnConnecting_AndAfterAMark_AndEndsWhenTheKeyIsReplaced()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        using HttpRequestMessage request = new(HttpMethod.Get, $"/displays/{key}/stream");
        using HttpResponseMessage response = await _anonymous.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using Stream body = await response.Content.ReadAsStreamAsync(timeout.Token);
        await using IAsyncEnumerator<SseItem<string>> events = SseParser.Create(body).EnumerateAsync(timeout.Token).GetAsyncEnumerator(timeout.Token);
        DisplayState first = (await NextStateAsync(events)).ShouldNotBeNull();

        // Act
        await MarkCurrentAsync(meet, good: true);
        DisplayState? afterMark = await NextStateAsync(events);
        (await _operator.PostAsync($"/meets/{meet}/platforms/1/display-key/renewal", null, CancellationToken.None)).EnsureSuccessStatusCode();

        // States of changes signalled before the renewal may still come; then the stream ends.
        int pending = 0;
        while (await NextStateAsync(events) is not null)
        {
            pending++;
        }

        // Assert
        first.LastMark.ShouldBeNull();
        afterMark.ShouldNotBeNull().LastMark.ShouldNotBeNull().Good.ShouldBeTrue();
        pending.ShouldBeLessThan(5);
        await ShouldBeNotFoundAsync(await _anonymous.GetAsync($"/displays/{key}/stream", CancellationToken.None));
    }

    [Fact]
    public async Task Get_Warmup_ListsTheRoundLeft_TheLiftsLeft_AndTheNextGroupsOpeners()
    {
        // Arrange
        (string meet, _) = await LivePlatformTestApi.RunningMeetAsync(_admin, _operator, [[100m, 60m, 120m], [110m, 70m, 130m], [105m, 65m, 125m]], groups: 2);
        string key = await KeyAsync(meet);

        // Act
        DisplayWarmup warmup = (await ReadAsync(key)).Warmup.ShouldNotBeNull();

        // Assert
        (warmup.GroupNumber, warmup.Discipline, warmup.Round).ShouldBe((1, Discipline.Squat, (short)1));
        warmup.LeftInRound.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            l => l.Weight.ShouldBe(105m),
            l => l.LiftsUntilTurn.ShouldBe(1));
        warmup.NextRound.ShouldBeEmpty();
        warmup.NextLift.ShouldBeNull();
        warmup.LiftsLeft.ShouldBe(6);
        warmup.LiftsUntilLock.ShouldBe(3);
        warmup.IsSingleLift.ShouldBeFalse();
        WarmupOpeners next = warmup.NextGroup.ShouldNotBeNull();
        (next.GroupNumber, next.Discipline).ShouldBe((2, Discipline.Squat));
        next.Lifters.ShouldHaveSingleItem().Weight.ShouldBe(110m);
    }

    [Fact]
    public async Task Get_Warmup_ShowsALifterOwingTheNextWeight_FromTheMark()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        await MarkCurrentAsync(meet, good: true);

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        WarmupWeight owed = state.Warmup.ShouldNotBeNull().NextRound.ShouldHaveSingleItem();
        owed.Weight.ShouldBeNull();
        owed.OwedSince.ShouldBe(state.LastMark.ShouldNotBeNull().JudgedAt);
        state.Warmup.LiftsLeft.ShouldBe(5);
        state.Warmup.LiftsUntilLock.ShouldBeNull();
    }

    [Fact]
    public async Task Get_Warmup_ShowsASkippedLifterOwingTheNextWeight_FromTheSkip()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        (await PostAsync(meet, "skips", new LiftCommand(lifters[0].ParticipationId, Discipline.Squat, 1))).EnsureSuccessStatusCode();
        PlatformState platform = (await _operator.GetFromJsonAsync<PlatformState>($"/meets/{meet}/platforms/1/", CancellationToken.None))!;

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        WarmupWeight owed = state.Warmup.ShouldNotBeNull().NextRound.ShouldHaveSingleItem();
        owed.Weight.ShouldBeNull();
        owed.OwedSince.ShouldBe(platform.PendingWeights.ShouldHaveSingleItem().MarkedAt);
    }

    [Fact]
    public async Task Get_Warmup_InTheThirdRound_ShowsTheGroupsOpenersForTheNextLift()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        await MarkCurrentAsync(meet, good: true);
        await MarkCurrentAsync(meet, good: true);

        // Act
        DisplayWarmup warmup = (await ReadAsync(key)).Warmup.ShouldNotBeNull();

        // Assert
        warmup.Round.ShouldBe((short)3);
        warmup.NextRound.ShouldBeEmpty();
        WarmupOpeners nextLift = warmup.NextLift.ShouldNotBeNull();
        (nextLift.GroupNumber, nextLift.Discipline).ShouldBe((1, Discipline.Bench));
        nextLift.Lifters.ShouldHaveSingleItem().Weight.ShouldBe(60m);
        warmup.NextGroup.ShouldNotBeNull().Discipline.ShouldBe(Discipline.Bench);
        warmup.LiftsLeft.ShouldBe(1);
    }

    [Fact]
    public async Task Get_GivesTheBreak_WithTheLiftingGroupsOpeners_AndTheBoard()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 55m, 120m]]);
        string key = await KeyAsync(meet);
        await MarkTimesAsync(meet, 6);

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        PlatformWait wait = state.Wait.ShouldNotBeNull();
        (wait.Kind, wait.Lift).ShouldBe((PlatformWaitKind.Break, Discipline.Bench));
        wait.Until.ShouldBe(state.LastMark.ShouldNotBeNull().JudgedAt.AddMinutes(20));
        state.Current.ShouldNotBeNull().Weight.ShouldBe(55m);
        WarmupOpeners openers = state.Warmup.ShouldNotBeNull().Openers.ShouldNotBeNull();
        (openers.GroupNumber, openers.Discipline).ShouldBe((1, Discipline.Bench));
        openers.Lifters.Select(l => l.Weight).ShouldBe([55m, 60m]);
        state.Rows.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Get_GivesTheBreakAndTheBoard_WhenNobodyHasAnOpenerYet()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m]]);
        string key = await KeyAsync(meet);
        await MarkTimesAsync(meet, 3);

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        state.Current.ShouldBeNull();
        state.Wait.ShouldNotBeNull();
        state.Warmup.ShouldNotBeNull().Openers.ShouldNotBeNull().Lifters.ShouldHaveSingleItem().Weight.ShouldBeNull();
        state.Rows.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Get_GivesTheStartBeforeASession_WithoutABoardBeforeTheFirstMark()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        DateOnly day = await TypeStartAsync(meet, new TimeOnly(9, 0));

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        PlatformWait wait = state.Wait.ShouldNotBeNull();
        (wait.Kind, wait.Until).ShouldBe((PlatformWaitKind.BeforeSession, day.ToDateTime(new TimeOnly(11, 0))));
        state.Warmup.ShouldNotBeNull().Openers.ShouldNotBeNull();
        state.Rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task Get_GivesNoWaitAndNoOpeners_OnceTheBarIsReady()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        await TypeStartAsync(meet, new TimeOnly(9, 0));
        PlatformState platform = (await _operator.GetFromJsonAsync<PlatformState>($"/meets/{meet}/platforms/1/", CancellationToken.None))!;
        (await PostAsync(meet, "bar-ready", new LiftCommand(platform.Current!.ParticipationId, Discipline.Squat, 1))).EnsureSuccessStatusCode();

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        state.Wait.ShouldBeNull();
        state.Warmup.ShouldNotBeNull().Openers.ShouldBeNull();
    }

    [Fact]
    public async Task Stream_SendsTheNewWait_WhenTheSessionsStartChanges()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        DateOnly day = await TypeStartAsync(meet, new TimeOnly(9, 0));
        await using DisplayStream stream = await DisplayStream.OpenAsync(_anonymous, key);
        await stream.NextAsync();

        // Act
        await TypeStartAsync(meet, new TimeOnly(10, 0));
        DisplayState changed = (await stream.NextAsync()).ShouldNotBeNull();

        // Assert
        changed.Wait.ShouldNotBeNull().Until.ShouldBe(day.ToDateTime(new TimeOnly(12, 0)));
    }

    [Fact]
    public async Task Stream_SendsTheState_OnTheFirstWakeUpOfANewDay()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]]);
        string key = await KeyAsync(meet);
        DateOnly today = NominationTestApi.Today;
        await PreparationTestApi.MoveMeetAsync(_admin, meet, today, today.AddDays(1));
        PreparationSession session = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions[0];
        (await PreparationTestApi.ChangeSessionAsync(_operator, meet, session.SessionId, today.AddDays(1), new TimeOnly(9, 0))).EnsureSuccessStatusCode();
        ManualTimeProvider clock = new();
        clock.Advance(new DateTimeOffset(today.ToDateTime(new TimeOnly(23, 59, 55), DateTimeKind.Utc)) - clock.GetUtcNow());
        await using WebApplicationFactory<Program> factory = fixture.Factory!.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        using HttpClient client = factory.CreateClient();
        await using DisplayStream stream = await DisplayStream.OpenAsync(client, key);
        DisplayState first = (await stream.NextAsync()).ShouldNotBeNull();

        // Act
        Task<DisplayState?> next = stream.NextAsync();

        while (!next.IsCompleted)
        {
            clock.Advance(TimeSpan.FromSeconds(10));
            await Task.Delay(50, CancellationToken.None);
        }

        // Assert
        first.Wait.ShouldBeNull();
        (await next).ShouldNotBeNull().Wait.ShouldNotBeNull().Kind.ShouldBe(PlatformWaitKind.BeforeSession);
    }

    [Fact]
    public async Task Get_GivesTheMovedStart_AfterAMarkOnTheOtherPlatform()
    {
        // Arrange
        (string meet, _) = await LateSessionTestApi.RunningMeetAsync(_admin, _operator, secondSessionPlatform: 2);
        List<MeetDisplayLink> links = (await _operator.GetFromJsonAsync<List<MeetDisplayLink>>($"/meets/{meet}/displays", CancellationToken.None))!;
        await LateSessionTestApi.MarkAtAsync(fixture, _operator, meet, times: 1, LateSessionTestApi.Today(12, 0));

        // Act
        DisplayState state = await ReadAsync(links[1].Key);

        // Assert
        PlatformWait wait = state.Wait.ShouldNotBeNull();
        (wait.Until, wait.AnnouncedStart, wait.IsEstimate).ShouldBe((LateSessionTestApi.Today(13, 30), LateSessionTestApi.Today(12, 30), true));
    }

    [Fact]
    public async Task Get_GivesTheNextGroupsMovedStart_WhenItLiftsInALaterSession()
    {
        // Arrange: a deadlift of session 1 is left two times at 12:05, so it ends 12:15.
        (string meet, _) = await LateSessionTestApi.RunningMeetAsync(_admin, _operator, secondSessionPlatform: 1);
        string key = await KeyAsync(meet);
        await LateSessionTestApi.MarkAtAsync(fixture, _operator, meet, times: 7, LateSessionTestApi.Today(12, 5));

        // Act
        DisplayState state = await ReadAsync(key);

        // Assert
        state.Warmup.ShouldNotBeNull().NextGroupStart.ShouldBe(new WarmupStart(LateSessionTestApi.Today(12, 35), LateSessionTestApi.Today(12, 30)));
    }

    // Null when the stream ended.
    private static async Task<DisplayState?> NextStateAsync(IAsyncEnumerator<SseItem<string>> events)
    {
        while (await events.MoveNextAsync())
        {
            if (events.Current.EventType == "state")
            {
                return JsonSerializer.Deserialize<DisplayState>(events.Current.Data, JsonSerializerOptions.Web)!;
            }
        }

        return null;
    }

    private static async Task ShouldBeNotFoundAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe(ErrorCodes.DisplaysNotFound);
    }

    private static async Task<string> ShouldBeForbiddenAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        string body = await response.Content.ReadAsStringAsync(CancellationToken.None);
        using JsonDocument problem = JsonDocument.Parse(body);
        problem.RootElement.GetProperty("title").GetString().ShouldBe(ErrorCodes.MeetOperatorsForbidden);
        return body;
    }

    private async Task<string> KeyAsync(string meet)
    {
        List<MeetDisplayLink> links = (await _operator.GetFromJsonAsync<List<MeetDisplayLink>>($"/meets/{meet}/displays", CancellationToken.None))!;
        return links.ShouldHaveSingleItem().Key;
    }

    private Task<HttpResponseMessage> PostAsync<TCommand>(string meet, string action, TCommand command) =>
        _operator.PostAsJsonAsync($"/meets/{meet}/platforms/1/{action}", command, CancellationToken.None);

    private async Task<DisplayState> ReadAsync(string key)
    {
        HttpResponseMessage response = await _anonymous.GetAsync($"/displays/{key}", CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DisplayState>(CancellationToken.None))!;
    }

    private async Task MarkCurrentAsync(string meet, bool good)
    {
        PlatformState state = (await _operator.GetFromJsonAsync<PlatformState>($"/meets/{meet}/platforms/1/", CancellationToken.None))!;
        MarkLiftCommand command = new(state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round, good);
        (await _operator.PostAsJsonAsync($"/meets/{meet}/platforms/1/marks", command, CancellationToken.None)).EnsureSuccessStatusCode();
    }

    private async Task MarkTimesAsync(string meet, int times)
    {
        for (int i = 0; i < times; i++)
        {
            await MarkCurrentAsync(meet, good: true);
        }
    }

    private async Task<DateOnly> TypeStartAsync(string meet, TimeOnly weighInFrom)
    {
        PreparationSession session = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions[0];
        (await PreparationTestApi.ChangeSessionAsync(_operator, meet, session.SessionId, session.Day, weighInFrom)).EnsureSuccessStatusCode();
        return session.Day;
    }

    private Task<(string Meet, List<LiveLifter> Lifters)> RunningMeetAsync(decimal[][] openers) =>
        LivePlatformTestApi.RunningMeetAsync(_admin, _operator, openers, groups: 1);
}
