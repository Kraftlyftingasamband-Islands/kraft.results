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
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms.Live;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

// Rule warnings, corrections, extra attempts, skips, withdrawals and undo on a running platform.
[Collection(nameof(NominationsCollection))]
public sealed class LivePlatformCorrectionTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _operator = fixture.Factory!.CreateClient();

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
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task RequestWeight_WarnsAndSavesNothing_WhenNotAMultipleOf2Point5()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 106m));

        // Assert
        await ShouldWarnAsync(response, "106,0 er ekki margfeldi af 2,5 kg.");
        (await ReadAsync(meet)).Table.ShouldHaveSingleItem().Attempts[1].Weight.ShouldBeNull();
    }

    [Fact]
    public async Task RequestWeight_SavesAndKeepsTheBrokenRule_WhenConfirmed()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 106m, Confirmed: true));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(meet)).Current!.Weight.ShouldBe(106m);
        List<PlatformAction> actions = await ActionsAsync(lifters[0].ParticipationId);
        PlatformAction kept = actions[^1];
        kept.Kind.ShouldBe(PlatformActionKind.Weight);
        kept.RulesBroken.ShouldBe("NotMultiple");
        kept.CreatedBy.ShouldBe(TestSeedConstants.MeetOperatorUser.Username);
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenLessThan2Point5AboveAGoodLift()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 100m));

        // Assert
        await ShouldWarnAsync(response, "100,0 er minna en 2,5 kg yfir gildri tilraun, 100,0.");
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenLighterThanAFailedLift()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[190m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: false)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 187.5m));

        // Assert
        await ShouldWarnAsync(response, "187,5 er léttara en síðasta tilraun, 190,0.");
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenTheOpenerIsChangedASecondTime()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 102.5m))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 105m));

        // Assert
        await ShouldWarnAsync(response, "Opnun hefur þegar verið breytt.");
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenTheOpenerIsChangedWithinTheLastThreeLiftsOfTheGroupBefore()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[1].ParticipationId, Discipline.Squat, 1, 85m));

        // Assert
        await ShouldWarnAsync(response, "Of seint að breyta opnun.");
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenASavedSecondAttemptIsChanged()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 105m))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 107.5m));

        // Assert
        await ShouldWarnAsync(response, "Ekki má breyta 2. tilraun eftir að hún er skráð.");
    }

    [Fact]
    public async Task RequestWeight_AllowsTwoChangesOfTheThirdDeadlift_AndWarnsOnTheThird()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Deadlift, 3);
        int id = lifters[0].ParticipationId;
        (await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Deadlift, 3, 135m))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage first = await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Deadlift, 3, 137.5m));
        HttpResponseMessage second = await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Deadlift, 3, 140m));
        HttpResponseMessage third = await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Deadlift, 3, 142.5m));

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        second.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldWarnAsync(third, "Ekki má breyta 3. tilraun aftur.");
    }

    [Fact]
    public async Task RequestWeight_AllowsTwoChangesOfTheThirdBenchInABenchOnlyMeet_AndWarnsOnTheThird()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[60m]], groups: 1, MeetCategory.Benchpress);
        await MarkUntilAsync(meet, Discipline.Bench, 3);
        int id = lifters[0].ParticipationId;
        (await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Bench, 3, 70m))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage first = await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Bench, 3, 72.5m));
        HttpResponseMessage second = await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Bench, 3, 75m));
        HttpResponseMessage third = await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Bench, 3, 77.5m));

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        second.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldWarnAsync(third, "Ekki má breyta 3. tilraun aftur.");
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenTheThirdBenchIsChangedInAFullMeet()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Bench, 3);
        int id = lifters[0].ParticipationId;
        (await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Bench, 3, 70m))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Bench, 3, 72.5m));

        // Assert
        await ShouldWarnAsync(response, "Ekki má breyta 3. tilraun eftir að hún er skráð.");
    }

    [Fact]
    public async Task RequestWeight_SavesALighterWeightAndKeepsTheRule_WhenConfirmed()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[190m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: false)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 187.5m, Confirmed: true));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(meet)).Current!.Weight.ShouldBe(187.5m);
        (await ActionsAsync(lifters[0].ParticipationId))[^1].RulesBroken.ShouldBe("LighterThanFailed");
    }

    [Fact]
    public async Task RequestWeight_SavesAChangedSecondAttemptAndKeepsTheRule_WhenConfirmed()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 105m))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 107.5m, Confirmed: true));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(meet)).Current!.Weight.ShouldBe(107.5m);
        (await ActionsAsync(lifters[0].ParticipationId))[^1].RulesBroken.ShouldBe("SavedAttemptChanged");
    }

    [Fact]
    public async Task RequestWeight_SavesAnOpenerChangedTooLateAndKeepsTheRule_WhenConfirmed()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[1].ParticipationId, Discipline.Squat, 1, 85m, Confirmed: true));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ActionsAsync(lifters[1].ParticipationId))[^1].RulesBroken.ShouldBe("OpenerTooLate");
    }

    [Fact]
    public async Task RequestWeight_SavesAStepUnder2Point5AndKeepsTheRule_WhenConfirmed()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 100m, Confirmed: true));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(meet)).Current!.Weight.ShouldBe(100m);
        (await ActionsAsync(lifters[0].ParticipationId))[^1].RulesBroken.ShouldBe("TooSmallStep");
    }

    [Fact]
    public async Task RequestWeight_SavesAnOpenerChangedASecondTimeAndKeepsTheRule_WhenConfirmed()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 102.5m))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 105m, Confirmed: true));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(meet)).Current!.Weight.ShouldBe(105m);
        (await ActionsAsync(lifters[0].ParticipationId))[^1].RulesBroken.ShouldBe("OpenerChangedTwice");
    }

    [Fact]
    public async Task RequestWeight_SavesAThirdChangeOfTheThirdDeadliftAndKeepsTheRule_WhenConfirmed()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Deadlift, 3);
        int id = lifters[0].ParticipationId;
        (await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Deadlift, 3, 135m))).EnsureSuccessStatusCode();
        (await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Deadlift, 3, 137.5m))).EnsureSuccessStatusCode();
        (await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Deadlift, 3, 140m))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Deadlift, 3, 142.5m, Confirmed: true));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(meet)).Current!.Weight.ShouldBe(142.5m);
        (await ActionsAsync(id))[^1].RulesBroken.ShouldBe("ThirdChangedAgain");
    }

    [Fact]
    public async Task RequestWeight_SavesAWeightLighterThanTheBarAndKeepsTheRule_WhenConfirmed()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[1].ParticipationId, Discipline.Squat, 1, 97.5m, Confirmed: true));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(meet)).Table.Single(r => r.ParticipationId == lifters[1].ParticipationId).Attempts[0].Weight.ShouldBe(97.5m);
        (await ActionsAsync(lifters[1].ParticipationId))[^1].RulesBroken.ShouldBe("LighterThanBar");
    }

    [Fact]
    public async Task Mark_RefusesAWeightBelowAnEarlierRound_WhenOnlyAnotherRuleWasConfirmed()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 96m, Confirmed: true))).EnsureSuccessStatusCode();
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await MarkAsync(meet, await ReadAsync(meet), good: true);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe(ErrorCodes.MeetsAttemptOutOfOrder);
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenTheOpenerIsChangedLaterThanThreeMinutesBeforeTheSessionStarts()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        PreparationSession session = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions[0];
        (await PreparationTestApi.ChangeSessionAsync(_operator, meet, session.SessionId, session.Day, new TimeOnly(9, 0))).EnsureSuccessStatusCode();
        RequestWeightCommand command = new(lifters[0].ParticipationId, Discipline.Squat, 1, 102.5m);

        // Act
        HttpResponseMessage late = await RequestWeightAtAsync(meet, command, session.Day.ToDateTime(new TimeOnly(10, 57, 1)));
        HttpResponseMessage inTime = await RequestWeightAtAsync(meet, command, session.Day.ToDateTime(new TimeOnly(10, 57)));

        // Assert
        await ShouldWarnAsync(late, "Of seint að breyta opnun.");
        inTime.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task RequestWeight_CountsTheDeadlineFromASuggestedStart_WorkedOutFromTheWholeMeet()
    {
        // Arrange: the session before has one lifter on platform 1 and three on platform 2, and starts at 11:00. Three
        // lifters take 20 minutes a lift, so it ends 12:40 and the next session is expected to start at 13:30.
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m], [80m, 50m, 100m], [80m, 50m, 100m], [80m, 50m, 100m]], groups: 2);
        MeetPreparation before = await PreparationTestApi.ReadAsync(_operator, meet);
        PreparationGroup last = before.Sessions[0].Groups[1];
        int secondPlatform = await PreparationTestApi.AddPlatformAsync(_operator, meet);
        int otherGroup = await PreparationTestApi.AddGroupAsync(_operator, meet, secondPlatform);
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([.. lifters.Skip(2).Select(l => l.Slug)], otherGroup), CancellationToken.None)).EnsureSuccessStatusCode();
        (await PreparationTestApi.ChangeGroupAsync(_operator, meet, last.GroupId, last.PlatformId, sessionId: null)).EnsureSuccessStatusCode();
        DateOnly day = before.Days[0];
        (await PreparationTestApi.ChangeSessionAsync(_operator, meet, before.Sessions[0].SessionId, day, new TimeOnly(9, 0))).EnsureSuccessStatusCode();
        RequestWeightCommand command = new(lifters[1].ParticipationId, Discipline.Squat, 1, 85m);

        // Act
        HttpResponseMessage late = await RequestWeightAtAsync(meet, command, day.ToDateTime(new TimeOnly(13, 27, 1)));
        HttpResponseMessage inTime = await RequestWeightAtAsync(meet, command, day.ToDateTime(new TimeOnly(13, 27)));

        // Assert
        (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions[1].StartsAt.ShouldBe(day.ToDateTime(new TimeOnly(13, 30)));
        await ShouldWarnAsync(late, "Of seint að breyta opnun.");
        inTime.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task RequestWeight_CountsTheDeadlineFromAMovedStart()
    {
        // Arrange: session 2 is announced at 12:30; a squat on platform 1 at 12:00 moves it to 13:30.
        (string meet, List<LiveLifter> lifters) = await LateSessionTestApi.RunningMeetAsync(_admin, _operator, secondSessionPlatform: 2);
        await LateSessionTestApi.MarkAtAsync(fixture, _operator, meet, times: 1, LateSessionTestApi.Today(12, 0));
        RequestWeightCommand command = new(lifters[1].ParticipationId, Discipline.Squat, 1, 85m);
        await using WebApplicationFactory<Program> lateClock = LateSessionTestApi.FactoryAt(fixture, LateSessionTestApi.Today(13, 27).AddSeconds(1));
        await using WebApplicationFactory<Program> freeClock = LateSessionTestApi.FactoryAt(fixture, LateSessionTestApi.Today(12, 35));
        using HttpClient atLate = lateClock.CreateClient();
        using HttpClient atFree = freeClock.CreateClient();

        // Act
        HttpResponseMessage late = await atLate.PostAsJsonAsync($"/meets/{meet}/platforms/2/requested-weights", command, CancellationToken.None);
        HttpResponseMessage free = await atFree.PostAsJsonAsync($"/meets/{meet}/platforms/2/requested-weights", command, CancellationToken.None);

        // Assert
        await ShouldWarnAsync(late, "Of seint að breyta opnun.");
        free.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Wait_FollowsTheStartAMarkOnTheOtherPlatformMoves_AndBackAfterUndo()
    {
        // Arrange
        (string meet, _) = await LateSessionTestApi.RunningMeetAsync(_admin, _operator, secondSessionPlatform: 2);

        // Act
        await LateSessionTestApi.MarkAtAsync(fixture, _operator, meet, times: 1, LateSessionTestApi.Today(12, 0));
        PlatformWait? late = (await _operator.GetFromJsonAsync<PlatformState>($"/meets/{meet}/platforms/2/", CancellationToken.None))!.Wait;
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        PlatformWait? undone = (await _operator.GetFromJsonAsync<PlatformState>($"/meets/{meet}/platforms/2/", CancellationToken.None))!.Wait;

        // Assert
        PlatformWait moved = late.ShouldNotBeNull();
        (moved.Until, moved.OpenersLockAt).ShouldBe((LateSessionTestApi.Today(13, 30), LateSessionTestApi.Today(13, 27)));
        (moved.AnnouncedStart, moved.IsEstimate).ShouldBe((LateSessionTestApi.Today(12, 30), true));
        PlatformWait announced = undone.ShouldNotBeNull();
        (announced.Until, announced.AnnouncedStart, announced.IsEstimate).ShouldBe((LateSessionTestApi.Today(12, 30), null, false));
    }

    [Fact]
    public async Task RequestWeight_SavesTheOpenerOfAGroup_WhenTheGroupBeforeItIsEmpty()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifters[0].Slug], null), CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[1].ParticipationId, Discipline.Squat, 1, 85m));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task RequestWeight_CountsTheBreakAsTwentyMinutes_WhenEveryoneInTheOtherGroupHasWithdrawn()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);
        (await PostAsync(meet, "withdrawals", new ParticipantCommand(lifters[0].ParticipationId))).EnsureSuccessStatusCode();
        await MarkUntilAsync(meet, Discipline.Bench, 1);
        DateTime lastMark = (await AttemptAsync(lifters[1].ParticipationId, Discipline.Squat, 3)).JudgedAt!.Value;
        RequestWeightCommand command = new(lifters[1].ParticipationId, Discipline.Bench, 1, 52.5m);

        // Act
        HttpResponseMessage late = await RequestWeightAtAsync(meet, command, lastMark.AddMinutes(17).AddSeconds(1));
        HttpResponseMessage inTime = await RequestWeightAtAsync(meet, command, lastMark.AddMinutes(16));

        // Assert
        await ShouldWarnAsync(late, "Of seint að breyta opnun.");
        inTime.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenTheThirdDeadliftIsChangedOnceTheBarIsReady()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Deadlift, 3);
        int id = lifters[0].ParticipationId;
        (await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Deadlift, 3, 135m))).EnsureSuccessStatusCode();
        (await PostAsync(meet, "bar-ready", Slot(await ReadAsync(meet)))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Deadlift, 3, 137.5m));

        // Assert
        await ShouldWarnAsync(response, "Ekki má breyta þyngd eftir að stöngin er tilbúin.");
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenTheWeightIsChangedOnceTheBarIsReadyInRound1()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await PostAsync(meet, "bar-ready", Slot(await ReadAsync(meet)))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 102.5m));

        // Assert
        await ShouldWarnAsync(response, "Ekki má breyta þyngd eftir að stöngin er tilbúin.");
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenTheWeightIsChangedOnceTheBarIsReadyInRound2()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 105m))).EnsureSuccessStatusCode();
        (await PostAsync(meet, "bar-ready", Slot(await ReadAsync(meet)))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 107.5m));

        // Assert
        await ShouldWarnAsync(response, "Ekki má breyta þyngd eftir að stöngin er tilbúin.");
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenAGivenWeightIsChangedOnceTheBarIsReady()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        (await PostAsync(meet, "bar-ready", Slot(await ReadAsync(meet)))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 110m));

        // Assert
        await ShouldWarnAsync(response, "Ekki má breyta þyngd eftir að stöngin er tilbúin.");
    }

    [Fact]
    public async Task RequestWeight_AddsTheWeightRules_ToTheBarReadyRule()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await PostAsync(meet, "bar-ready", Slot(await ReadAsync(meet)))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 101m));

        // Assert
        await ShouldWarnAsync(response, "101,0 er ekki margfeldi af 2,5 kg. Ekki má breyta þyngd eftir að stöngin er tilbúin.");
    }

    [Fact]
    public async Task RequestWeight_SavesAChangeAfterTheBarIsReadyAndKeepsTheRule_WhenConfirmed()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        int id = lifters[0].ParticipationId;
        (await PostAsync(meet, "bar-ready", Slot(await ReadAsync(meet)))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Squat, 1, 102.5m, Confirmed: true));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        PlatformState state = await ReadAsync(meet);
        state.Current!.ParticipationId.ShouldBe(id);
        state.Current.Weight.ShouldBe(102.5m);
        (await ActionsAsync(id))[^1].RulesBroken.ShouldBe("ChangedAfterBarReady");
    }

    [Fact]
    public async Task RequestWeight_KeepsTheClockRunning_WhenAChangeAfterTheBarIsReadyIsConfirmed()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        int id = lifters[0].ParticipationId;
        (await PostAsync(meet, "bar-ready", Slot(await ReadAsync(meet)))).EnsureSuccessStatusCode();
        DateTime startedAt = (await ReadAsync(meet)).Clock.ShouldNotBeNull().StartedAt;

        // Act
        (await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Squat, 1, 102.5m, Confirmed: true))).EnsureSuccessStatusCode();

        // Assert
        AttemptClock clock = (await ReadAsync(meet)).Clock.ShouldNotBeNull();
        clock.StartedAt.ShouldBe(startedAt);
        clock.StoppedAt.ShouldBeNull();
    }

    [Fact]
    public async Task RequestWeight_Warns_WhenLighterThanTheWeightLastOnTheBarInTheRound()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[1].ParticipationId, Discipline.Squat, 1, 97.5m));

        // Assert
        await ShouldWarnAsync(response, "97,5 er léttara en síðasta þyngd á stönginni, 100,0.");
    }

    [Fact]
    public async Task Mark_RecordsAConfirmedWeightLighterThanAnEarlierRound()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[190m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: false)).EnsureSuccessStatusCode();
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 187.5m, Confirmed: true))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await MarkAsync(meet, await ReadAsync(meet), good: true);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AttemptAsync(lifters[0].ParticipationId, Discipline.Squat, 2)).Weight.ShouldBe(187.5m);
    }

    [Fact]
    public async Task CorrectAttempt_ChangesTheResultAndWeight_AndKeepsTheJudgedTime()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: false)).EnsureSuccessStatusCode();
        Attempt before = await AttemptAsync(lifters[0].ParticipationId, Discipline.Squat, 1);

        // Act
        HttpResponseMessage response = await PostAsync(meet, "corrections/attempts", new CorrectAttemptCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 102.5m, Good: true));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Attempt after = await AttemptAsync(lifters[0].ParticipationId, Discipline.Squat, 1);
        after.Weight.ShouldBe(102.5m);
        after.Good.ShouldBeTrue();
        after.JudgedAt.ShouldBe(before.JudgedAt);
        (await SquatAsync(lifters[0].ParticipationId)).ShouldBe(102.5m);
    }

    [Fact]
    public async Task CorrectAttempt_Warns_ForAWeightNotAMultipleOf2Point5()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await PostAsync(meet, "corrections/attempts", new CorrectAttemptCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 101m, Good: true));

        // Assert
        await ShouldWarnAsync(response, "101,0 er ekki margfeldi af 2,5 kg.");
        (await AttemptAsync(lifters[0].ParticipationId, Discipline.Squat, 1)).Weight.ShouldBe(100m);
    }

    [Fact]
    public async Task CorrectAttempt_Warns_WhenHeavierThanALaterRound()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await PostAsync(meet, "corrections/attempts", new CorrectAttemptCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 105m, Good: true));

        // Assert
        await ShouldWarnAsync(response, "105,0 er þyngra en 2. tilraun, 102,5.");
        (await AttemptAsync(lifters[0].ParticipationId, Discipline.Squat, 1)).Weight.ShouldBe(100m);
    }

    [Fact]
    public async Task CorrectAttempt_SavesAWeightHeavierThanALaterRoundAndKeepsTheRule_WhenConfirmed()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await PostAsync(meet, "corrections/attempts", new CorrectAttemptCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 105m, Good: true, Confirmed: true));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AttemptAsync(lifters[0].ParticipationId, Discipline.Squat, 1)).Weight.ShouldBe(105m);
        PlatformAction kept = (await ActionsAsync(lifters[0].ParticipationId))[^1];
        kept.Kind.ShouldBe(PlatformActionKind.CorrectAttempt);
        kept.RulesBroken.ShouldBe("HeavierThanLater");
    }

    [Fact]
    public async Task Mark_RecordsALaterRoundBelowAnEarlierOne_AfterAConfirmedLighterRound()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[190m, 60m, 120m]], groups: 1);
        int id = lifters[0].ParticipationId;
        (await MarkAsync(meet, await ReadAsync(meet), good: false)).EnsureSuccessStatusCode();
        (await RequestWeightAsync(meet, new RequestWeightCommand(id, Discipline.Squat, 2, 187.5m, Confirmed: true))).EnsureSuccessStatusCode();
        (await MarkAsync(meet, await ReadAsync(meet), good: false)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await MarkAsync(meet, await ReadAsync(meet), good: true);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AttemptAsync(id, Discipline.Squat, 3)).Weight.ShouldBe(187.5m);
    }

    [Fact]
    public async Task State_ListsAFinishedGroupsLifters_AndTheirAttemptsCanStillBeCorrected()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);
        for (int i = 0; i < 3; i++)
        {
            (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        }

        // Act
        PlatformState state = await ReadAsync(meet);
        HttpResponseMessage response = await PostAsync(meet, "corrections/attempts", new CorrectAttemptCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 100m, Good: false));

        // Assert
        state.Position!.GroupNumber.ShouldBe(2);
        PlatformOtherGroup other = state.OtherGroups.ShouldHaveSingleItem();
        other.GroupNumber.ShouldBe(1);
        other.Discipline.ShouldBe(Discipline.Squat);
        PlatformTableRow row = other.Rows.ShouldHaveSingleItem();
        row.ParticipationId.ShouldBe(lifters[0].ParticipationId);
        row.Marked.Count.ShouldBe(3);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AttemptAsync(lifters[0].ParticipationId, Discipline.Squat, 1)).Good.ShouldBeFalse();
    }

    [Fact]
    public async Task State_ListsEveryGroup_OnceThePlatformIsFinished()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[60m]], groups: 1, MeetCategory.Benchpress);
        for (int i = 0; i < 3; i++)
        {
            (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        }

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Position.ShouldBeNull();
        state.OtherGroups.ShouldHaveSingleItem().Rows.ShouldHaveSingleItem().ParticipationId.ShouldBe(lifters[0].ParticipationId);
    }

    [Fact]
    public async Task State_ListsAWaitingGroupWithTheFirstLift_BeforeItHasAMark()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        PlatformOtherGroup waiting = state.OtherGroups.ShouldHaveSingleItem();
        waiting.GroupNumber.ShouldBe(2);
        waiting.Discipline.ShouldBe(Discipline.Squat);
        PlatformTableRow row = waiting.Rows.ShouldHaveSingleItem();
        row.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        row.Openers.ShouldBe([new PlatformOpener(Discipline.Squat, 80m), new PlatformOpener(Discipline.Bench, 50m), new PlatformOpener(Discipline.Deadlift, 100m)]);
    }

    [Fact]
    public async Task State_ListsTheWaitingGroupsOfEverySession_InLiftingOrder()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetInTwoSessionsAsync();

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        (state.Position!.GroupNumber, state.Position.SessionNumber, state.Current!.ParticipationId).ShouldBe((1, 1, lifters[0].ParticipationId));
        state.OtherGroups.Select(g => (g.GroupNumber, g.SessionNumber, g.Rows.Single().ParticipationId))
            .ShouldBe([(2, 1, lifters[1].ParticipationId), (3, 2, lifters[2].ParticipationId)]);
    }

    [Fact]
    public async Task State_GivesTheSecondSessionsNumber_OnceItsGroupLifts()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetInTwoSessionsAsync();
        (await PostAsync(meet, "withdrawals", new ParticipantCommand(lifters[0].ParticipationId))).EnsureSuccessStatusCode();
        (await PostAsync(meet, "withdrawals", new ParticipantCommand(lifters[1].ParticipationId))).EnsureSuccessStatusCode();

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        (state.Position!.GroupNumber, state.Position.SessionNumber, state.Current!.ParticipationId).ShouldBe((3, 2, lifters[2].ParticipationId));
        state.OtherGroups.Select(g => (g.GroupNumber, g.SessionNumber)).ShouldBe([(1, 1), (2, 1)]);
    }

    [Fact]
    public async Task State_GivesAMissingOpenerANullWeight_InTheOpeners()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m]], groups: 2);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.OtherGroups.Single().Rows.Single().Openers.ShouldBe([new PlatformOpener(Discipline.Squat, 80m), new PlatformOpener(Discipline.Bench, 50m), new PlatformOpener(Discipline.Deadlift, null)]);
    }

    [Fact]
    public async Task State_LeavesOutTheLiftBeingLifted_FromTheOpeners()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Table.Single().Openers.ShouldBe([new PlatformOpener(Discipline.Bench, 60m), new PlatformOpener(Discipline.Deadlift, 120m)]);
    }

    [Fact]
    public async Task State_LeavesOutAJudgedLift_FromTheOpeners_OnceTheSquatIsDone()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Bench, 1);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Table.Single().Openers.Select(o => o.Discipline).ShouldBe([Discipline.Deadlift]);
    }

    [Fact]
    public async Task State_LeavesOutASkippedFirstRound_FromTheOpeners()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 65m, 130m]], groups: 1);
        (await PostAsync(meet, "skips", new LiftCommand(lifters[0].ParticipationId, Discipline.Squat, 1))).EnsureSuccessStatusCode();
        await MarkUntilAsync(meet, Discipline.Bench, 1);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Table.Single(r => r.ParticipationId == lifters[0].ParticipationId).Openers.Select(o => o.Discipline).ShouldBe([Discipline.Deadlift]);
    }

    [Fact]
    public async Task State_GivesAWithdrawnLifterNoOpeners()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);
        (await PostAsync(meet, "withdrawals", new ParticipantCommand(lifters[0].ParticipationId))).EnsureSuccessStatusCode();

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.OtherGroups.Single(g => g.GroupNumber == 1).Rows.Single().Openers.ShouldBeEmpty();
    }

    [Fact]
    public async Task RequestWeight_SavesABenchOpenerDuringTheSquat_AndUndoRestoresIt()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        HttpResponseMessage saved = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Bench, 1, 65m));
        PlatformState after = await ReadAsync(meet);
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        PlatformState undone = await ReadAsync(meet);

        // Assert
        saved.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        after.Table.Single().Openers.ShouldContain(new PlatformOpener(Discipline.Bench, 65m));
        undone.Table.Single().Openers.ShouldContain(new PlatformOpener(Discipline.Bench, 60m));
    }

    [Fact]
    public async Task CorrectRack_ChangesTheRackSettings()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        RackSettings settings = RackSettings.None with { SquatRackHeight = 12, SquatRackPosition = SquatRackPosition.Straight };

        // Act
        HttpResponseMessage response = await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, settings, RackTestApi.All));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(meet)).Table.ShouldHaveSingleItem().Settings.ShouldBe(settings);
    }

    [Fact]
    public async Task CorrectRack_LeavesASettingOutsideChanged_AsItIs()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        RackSettings current = new(10, SquatRackPosition.LeftIn, "Lyftir með belti", 8, 4, 10, "Fætur á kubbum");
        await RackTestApi.ChangeAllAsync(_operator, meet, lifters[0].Slug, current);
        RackSettings sent = RackSettings.None with { SquatRackHeight = 12, BenchLiftOff = false };

        // Act
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, sent, [RackSetting.SquatRackHeight]))).EnsureSuccessStatusCode();
        RackSettings onParticipation = await SettingsAsync(meet, lifters[0]);
        RackSettings onRegistration = await RegistrationSettingsAsync(meet, lifters[0]);

        // Assert
        onParticipation.ShouldBe(current with { SquatRackHeight = 12 });
        onRegistration.ShouldBe(current with { SquatRackHeight = 12 });
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    public async Task CorrectRack_StoresNoAction_WhenNothingChanged(string changed)
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        using StringContent body = new($$"""{"participationId":{{lifters[0].ParticipationId}},"settings":{"squatRackHeight":12},"changed":{{changed}}}""", System.Text.Encoding.UTF8, "application/json");

        // Act
        HttpResponseMessage response = await _operator.PostAsync(Url(meet, "corrections/rack"), body, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SettingsAsync(meet, lifters[0])).ShouldBe(RackSettings.None);
        (await ActionsAsync(lifters[0].ParticipationId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task CorrectRack_ReturnsBadRequest_ForASettingThatDoesNotExist()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        CorrectRackCommand command = new(lifters[0].ParticipationId, RackSettings.None with { SquatRackHeight = 12 }, [RackSetting.SquatRackHeight, (RackSetting)99]);

        // Act
        HttpResponseMessage response = await PostAsync(meet, "corrections/rack", command);

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.BadRequest, ErrorCodes.WeighInRackSettingUnknown);
        (await SettingsAsync(meet, lifters[0])).ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task CorrectRack_ReturnsConflictAndSavesNothing_WhenItLosesADeadlock()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        HttpResponseMessage response = await RegistrationRace.SendIntoDeadlockAsync(
            fixture,
            _admin,
            meet,
            () => PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, RackSettings.None with { SquatRackHeight = 12 }, [RackSetting.SquatRackHeight])));

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, ErrorCodes.PlatformsChanged);
        (await SettingsAsync(meet, lifters[0])).ShouldBe(RackSettings.None);
        (await ActionsAsync(lifters[0].ParticipationId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task CorrectRack_ChangesTheRegistrationToo()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        RackSettings settings = new(12, SquatRackPosition.In, "Lyftir með belti", 8, 4, 10, "Fætur á kubbum");

        // Act
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, settings, RackTestApi.All))).EnsureSuccessStatusCode();

        // Assert
        (await RegistrationSettingsAsync(meet, lifters[0])).ShouldBe(settings);
    }

    [Fact]
    public async Task CorrectRack_SavesNoLiftOff_OnTheParticipationAndTheRegistration()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        RackSettings settings = RackSettings.None with { BenchLiftOff = false };

        // Act
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, settings, RackTestApi.All))).EnsureSuccessStatusCode();
        RackSettings onPlatform = (await ReadAsync(meet)).Table.ShouldHaveSingleItem().Settings;
        RackSettings onParticipation = await SettingsAsync(meet, lifters[0]);
        RackSettings onRegistration = await RegistrationSettingsAsync(meet, lifters[0]);

        // Assert
        onPlatform.ShouldBe(settings);
        onParticipation.ShouldBe(settings);
        onRegistration.ShouldBe(settings);
    }

    [Fact]
    public async Task CorrectRack_ReturnsBadRequest_ForNoLiftOffInAMeetWithoutTheBenchPress()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[120m]], groups: 1, MeetCategory.Deadlift);

        // Act
        HttpResponseMessage response = await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, RackSettings.None with { BenchLiftOff = false }, RackTestApi.All));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe(ErrorCodes.WeighInLiftNotContested);
        (await SettingsAsync(meet, lifters[0])).ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task CorrectRack_AcceptsALiftOff_InAMeetWithoutTheBenchPress()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[120m]], groups: 1, MeetCategory.Deadlift);

        // Act
        HttpResponseMessage response = await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, RackSettings.None with { BenchLiftOff = true }, RackTestApi.All));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task CorrectRack_AndItsUndo_ChangeTheSettingsOfALifterWithoutARegistration()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        Lifter unregistered = await AddUnregisteredLifterAsync(meet);
        RackSettings settings = RackSettings.None with { SquatRackHeight = 12 };

        // Act
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(unregistered.ParticipationId, settings, RackTestApi.All))).EnsureSuccessStatusCode();
        RackSettings corrected = await SettingsAsync(meet, unregistered);
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        RackSettings undone = await SettingsAsync(meet, unregistered);

        // Assert
        corrected.ShouldBe(settings);
        undone.ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task State_ListsTheMeetsLifts_SoTheDialogOffersOnlyContestedRacks()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[60m]], groups: 1, MeetCategory.Benchpress);

        // Act
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Lifts.ShouldBe([Discipline.Bench]);
    }

    [Fact]
    public async Task CorrectRack_ChangesTheBenchSettings_DuringTheSquat()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        RackSettings settings = RackSettings.None with { BenchRackHeight = 8, BenchSafetyHeight = 4 };

        // Act
        HttpResponseMessage response = await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, settings, RackTestApi.All));
        PlatformState state = await ReadAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        state.Position!.Discipline.ShouldBe(Discipline.Squat);
        state.Table.ShouldHaveSingleItem().Settings.ShouldBe(settings);
    }

    [Fact]
    public async Task ExtraAttempt_TakesBackTheAttempt_AndTheLifterRepeatsTheRoundAtItsEnd()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m], [120m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: false)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await PostAsync(meet, "extra-attempts", new LiftCommand(lifters[0].ParticipationId, Discipline.Squat, 1));
        PlatformState state = await ReadAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AttemptCountAsync(lifters[0].ParticipationId)).ShouldBe(0);
        state.Position!.Round.ShouldBe((short)1);
        state.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        state.Next.Select(n => n.ParticipationId).ShouldBe([lifters[2].ParticipationId, lifters[0].ParticipationId]);
    }

    [Fact]
    public async Task ExtraAttempt_FollowsAtOnce_InTheThirdDeadlift()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 130m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Deadlift, 3);
        PlatformState third = await ReadAsync(meet);
        int first = third.Current!.ParticipationId;
        (await MarkAsync(meet, third, good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await PostAsync(meet, "extra-attempts", new LiftCommand(first, Discipline.Deadlift, 3));
        PlatformState state = await ReadAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        state.Current!.ParticipationId.ShouldBe(first);
        state.Next.ShouldHaveSingleItem().ParticipationId.ShouldNotBe(first);
    }

    [Fact]
    public async Task ExtraAttempt_RepeatsTheLastLiftOfAGroupsLift_BeforeTheNextLiftHasAMark()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 130m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Squat, 3);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        PlatformState last = await ReadAsync(meet);
        int lastLifter = last.Current!.ParticipationId;
        (await MarkAsync(meet, last, good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await PostAsync(meet, "extra-attempts", new LiftCommand(lastLifter, Discipline.Squat, 3));
        PlatformState state = await ReadAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        state.Position!.Discipline.ShouldBe(Discipline.Squat);
        state.Position.Round.ShouldBe((short)3);
        state.Current!.ParticipationId.ShouldBe(lastLifter);
    }

    [Fact]
    public async Task ExtraAttempt_IsRefused_OnceTheNextLiftHasAMark()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 130m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Squat, 3);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        PlatformState last = await ReadAsync(meet);
        int lastLifter = last.Current!.ParticipationId;
        (await MarkAsync(meet, last, good: true)).EnsureSuccessStatusCode();
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await PostAsync(meet, "extra-attempts", new LiftCommand(lastLifter, Discipline.Squat, 3));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse error = (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!;
        error.Code.ShouldBe(ErrorCodes.PlatformsExtraAttemptNotAllowed);
        (await AttemptAsync(lastLifter, Discipline.Squat, 3)).Good.ShouldBeTrue();
    }

    [Fact]
    public async Task ExtraAttempt_BringsTheLifterBack_OnceThePlatformIsFinished()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[60m]], groups: 1, MeetCategory.Benchpress);
        for (int i = 0; i < 3; i++)
        {
            (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        }

        // Act
        HttpResponseMessage response = await PostAsync(meet, "extra-attempts", new LiftCommand(lifters[0].ParticipationId, Discipline.Bench, 3));
        PlatformState state = await ReadAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        state.Current!.ParticipationId.ShouldBe(lifters[0].ParticipationId);
        state.Position!.Round.ShouldBe((short)3);
    }

    [Fact]
    public async Task Skip_LeavesTheRoundWithoutAnAttempt_AndGivesTheNextRoundTheSameWeight()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);

        // Act
        HttpResponseMessage response = await PostAsync(meet, "skips", new LiftCommand(lifters[0].ParticipationId, Discipline.Squat, 1));
        PlatformState skipped = await ReadAsync(meet);
        (await MarkAsync(meet, skipped, good: true)).EnsureSuccessStatusCode();
        PlatformState second = await ReadAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        skipped.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        (await AttemptCountAsync(lifters[0].ParticipationId)).ShouldBe(0);
        second.Position!.Round.ShouldBe((short)2);
        second.Current!.ParticipationId.ShouldBe(lifters[0].ParticipationId);
        second.Current.Weight.ShouldBe(100m);
    }

    [Fact]
    public async Task Withdraw_TakesTheLifterOutOfTheOrder_AndResumeBringsThemBack()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        ParticipantCommand lifter = new(lifters[0].ParticipationId);

        // Act
        (await PostAsync(meet, "withdrawals", lifter)).EnsureSuccessStatusCode();
        PlatformState withdrawn = await ReadAsync(meet);
        (await PostAsync(meet, "resumptions", lifter)).EnsureSuccessStatusCode();
        PlatformState resumed = await ReadAsync(meet);

        // Assert
        withdrawn.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        withdrawn.Next.ShouldBeEmpty();
        withdrawn.Table.Single(r => r.ParticipationId == lifter.ParticipationId).Withdrawn.ShouldBeTrue();
        resumed.Current!.ParticipationId.ShouldBe(lifters[0].ParticipationId);
    }

    [Fact]
    public async Task Undo_OfAMark_TakesBackTheAttemptAndTheGivenWeight()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        PlatformState second = await ReadAsync(meet);
        (await PostAsync(meet, "bar-ready", Slot(second))).EnsureSuccessStatusCode();
        (await MarkAsync(meet, second, good: true)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await UndoAsync(meet);
        PlatformState state = await ReadAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AttemptCountAsync(lifters[0].ParticipationId)).ShouldBe(1);
        state.Position!.Round.ShouldBe((short)2);
        state.Current!.IsWeightGiven.ShouldBeTrue();
        state.Clock.ShouldNotBeNull();
        (await SquatAsync(lifters[0].ParticipationId)).ShouldBe(100m);
    }

    [Fact]
    public async Task Undo_OfAWeight_RestoresTheWeightBefore()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 110m))).EnsureSuccessStatusCode();

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();

        // Assert
        (await ReadAsync(meet)).Current!.Weight.ShouldBe(100m);
    }

    [Fact]
    public async Task Undo_OfTheClockPresses_TakesBackEachInTurn()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        PlatformState state = await ReadAsync(meet);
        (await PostAsync(meet, "bar-ready", Slot(state))).EnsureSuccessStatusCode();
        (await PostAsync(meet, "lift-started", Slot(state))).EnsureSuccessStatusCode();

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        PlatformState afterLiftStarted = await ReadAsync(meet);
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        PlatformState afterBarReady = await ReadAsync(meet);

        // Assert
        afterLiftStarted.Clock.ShouldNotBeNull().StoppedAt.ShouldBeNull();
        afterBarReady.Clock.ShouldBeNull();
    }

    [Fact]
    public async Task Undo_OfASkip_PutsTheLifterBackInTheRound()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        (await PostAsync(meet, "skips", new LiftCommand(lifters[0].ParticipationId, Discipline.Squat, 1))).EnsureSuccessStatusCode();

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();

        // Assert
        (await ReadAsync(meet)).Current!.ParticipationId.ShouldBe(lifters[0].ParticipationId);
    }

    [Fact]
    public async Task Skip_ThenSavingThePendingWeight_OrdersTheNextRoundByIt()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        (await PostAsync(meet, "skips", new LiftCommand(lifters[0].ParticipationId, Discipline.Squat, 1))).EnsureSuccessStatusCode();
        PendingNextWeight pending = (await ReadAsync(meet)).PendingWeights.ShouldHaveSingleItem();

        // Act
        (await RequestWeightAsync(meet, new RequestWeightCommand(pending.ParticipationId, pending.Discipline, pending.Round, 125m))).EnsureSuccessStatusCode();
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        PlatformState second = await ReadAsync(meet);

        // Assert
        second.Position!.Round.ShouldBe((short)2);
        second.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        second.Next.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            n => n.ParticipationId.ShouldBe(lifters[0].ParticipationId),
            n => n.Weight.ShouldBe(125m));
    }

    [Fact]
    public async Task RequestWeight_SavesAWeightLighterThanTheSkippedOne_WithoutAWarning()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        (await PostAsync(meet, "skips", new LiftCommand(lifters[0].ParticipationId, Discipline.Squat, 1))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 2, 95m));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Skip_ThenSavingTheMissingWeight_MakesTheLifterCurrent()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[]], groups: 1);
        (await PostAsync(meet, "skips", new LiftCommand(lifters[0].ParticipationId, Discipline.Squat, 1))).EnsureSuccessStatusCode();
        PlatformState skipped = await ReadAsync(meet);
        MissingOpener missing = skipped.MissingOpeners.ShouldHaveSingleItem();

        // Act
        (await RequestWeightAsync(meet, new RequestWeightCommand(missing.ParticipationId, Discipline.Squat, missing.Round, 100m))).EnsureSuccessStatusCode();
        PlatformState saved = await ReadAsync(meet);

        // Assert
        skipped.PendingWeights.ShouldBeEmpty();
        missing.Round.ShouldBe((short)2);
        saved.Current.ShouldNotBeNull().ParticipationId.ShouldBe(lifters[0].ParticipationId);
    }

    [Fact]
    public async Task Undo_OfASkip_ClosesThePendingWeight()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        (await PostAsync(meet, "skips", new LiftCommand(lifters[0].ParticipationId, Discipline.Squat, 1))).EnsureSuccessStatusCode();
        (await ReadAsync(meet)).PendingWeights.ShouldHaveSingleItem();

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();

        // Assert
        (await ReadAsync(meet)).PendingWeights.ShouldBeEmpty();
    }

    [Fact]
    public async Task Undo_OfAWithdrawalAndAResumption_TakesBackEach()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        ParticipantCommand lifter = new(lifters[0].ParticipationId);
        (await PostAsync(meet, "withdrawals", lifter)).EnsureSuccessStatusCode();
        (await PostAsync(meet, "resumptions", lifter)).EnsureSuccessStatusCode();

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        PlatformState afterResume = await ReadAsync(meet);
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        PlatformState afterWithdraw = await ReadAsync(meet);

        // Assert
        afterResume.Current!.ParticipationId.ShouldBe(lifters[1].ParticipationId);
        afterWithdraw.Current!.ParticipationId.ShouldBe(lifters[0].ParticipationId);
    }

    [Fact]
    public async Task Undo_OfAnExtraAttempt_RestoresTheAttemptWithItsJudgedTime()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: false)).EnsureSuccessStatusCode();
        Attempt before = await AttemptAsync(lifters[0].ParticipationId, Discipline.Squat, 1);
        (await PostAsync(meet, "extra-attempts", new LiftCommand(lifters[0].ParticipationId, Discipline.Squat, 1))).EnsureSuccessStatusCode();

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();

        // Assert
        Attempt after = await AttemptAsync(lifters[0].ParticipationId, Discipline.Squat, 1);
        after.Weight.ShouldBe(100m);
        after.Good.ShouldBeFalse();
        after.JudgedAt.ShouldBe(before.JudgedAt);
        (await ReadAsync(meet)).Next.ShouldBeEmpty();
    }

    [Fact]
    public async Task Undo_OfACorrection_RestoresTheAttempt()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: false)).EnsureSuccessStatusCode();
        (await PostAsync(meet, "corrections/attempts", new CorrectAttemptCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 100m, Good: true))).EnsureSuccessStatusCode();

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();

        // Assert
        (await AttemptAsync(lifters[0].ParticipationId, Discipline.Squat, 1)).Good.ShouldBeFalse();
        (await SquatAsync(lifters[0].ParticipationId)).ShouldBe(0m);
    }

    [Fact]
    public async Task Undo_OfARackCorrection_RestoresTheSettings()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, RackSettings.None with { SquatRackHeight = 12 }, RackTestApi.All))).EnsureSuccessStatusCode();

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();

        // Assert
        (await ReadAsync(meet)).Table.ShouldHaveSingleItem().Settings.ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task Undo_OfARackCorrection_RestoresTheRegistrationToo()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        RackSettings before = new(10, SquatRackPosition.LeftIn, "Lyftir með belti", 8, 4, 10, "Fætur á kubbum");
        await RackTestApi.ChangeAllAsync(_operator, meet, lifters[0].Slug, before);
        RackSettings corrected = new(12, SquatRackPosition.In, null, 9, 5, 11, "Engir kubbar");
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, corrected, RackTestApi.All))).EnsureSuccessStatusCode();

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        RackSettings onParticipation = await SettingsAsync(meet, lifters[0]);
        RackSettings onRegistration = await RegistrationSettingsAsync(meet, lifters[0]);

        // Assert
        onParticipation.ShouldBe(before);
        onRegistration.ShouldBe(before);
    }

    [Fact]
    public async Task Undo_OfACorrectionToNoLiftOff_RestoresTheLiftOffOnBothRows()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, RackSettings.None with { BenchLiftOff = false }, RackTestApi.All))).EnsureSuccessStatusCode();
        bool corrected = (await SettingsAsync(meet, lifters[0])).BenchLiftOff;

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        RackSettings onParticipation = await SettingsAsync(meet, lifters[0]);
        RackSettings onRegistration = await RegistrationSettingsAsync(meet, lifters[0]);

        // Assert
        corrected.ShouldBeFalse();
        onParticipation.BenchLiftOff.ShouldBeTrue();
        onRegistration.BenchLiftOff.ShouldBeTrue();
    }

    [Fact]
    public async Task Undo_OfACorrectionThatLeftTheLiftOffAlone_KeepsNoLiftOff()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        RackSettings noLiftOff = RackSettings.None with { BenchLiftOff = false };
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, noLiftOff, RackTestApi.All))).EnsureSuccessStatusCode();
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, noLiftOff with { SquatRackHeight = 12 }, RackTestApi.All))).EnsureSuccessStatusCode();

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        RackSettings onParticipation = await SettingsAsync(meet, lifters[0]);
        RackSettings onRegistration = await RegistrationSettingsAsync(meet, lifters[0]);

        // Assert
        onParticipation.ShouldBe(noLiftOff);
        onRegistration.ShouldBe(noLiftOff);
    }

    [Fact]
    public async Task Undo_OfASquatCorrection_KeepsABenchSettingChangedSince()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, RackSettings.None with { SquatRackHeight = 12 }, RackTestApi.All))).EnsureSuccessStatusCode();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifters[0].Slug, RackSettings.None with { SquatRackHeight = 12, BenchRackHeight = 8 });

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        RackSettings onParticipation = await SettingsAsync(meet, lifters[0]);
        RackSettings onRegistration = await RegistrationSettingsAsync(meet, lifters[0]);

        // Assert
        onParticipation.ShouldBe(RackSettings.None with { BenchRackHeight = 8 });
        onRegistration.ShouldBe(RackSettings.None with { BenchRackHeight = 8 });
    }

    [Fact]
    public async Task Undo_OfARackCorrection_KeepsASettingItChangedThatWasChangedSince()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        RackSettings corrected = RackSettings.None with { SquatRackHeight = 12, SquatNote = "Lyftir með belti" };
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, corrected, RackTestApi.All))).EnsureSuccessStatusCode();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifters[0].Slug, corrected with { SquatRackHeight = 14 });

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        RackSettings onParticipation = await SettingsAsync(meet, lifters[0]);
        RackSettings onRegistration = await RegistrationSettingsAsync(meet, lifters[0]);

        // Assert
        onParticipation.ShouldBe(RackSettings.None with { SquatRackHeight = 14 });
        onRegistration.ShouldBe(RackSettings.None with { SquatRackHeight = 14 });
    }

    [Fact]
    public async Task Undo_PassesOverARackCorrectionThatChangedNothing()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 102.5m))).EnsureSuccessStatusCode();
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, RackSettings.None, RackTestApi.All))).EnsureSuccessStatusCode();

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();

        // Assert
        (await ReadAsync(meet)).Current!.Weight.ShouldBe(100m);
        (await ActionsAsync(lifters[0].ParticipationId)).Single(a => a.Kind == PlatformActionKind.CorrectRack).UndoneAt.ShouldBeNull();
    }

    [Fact]
    public async Task Undo_PassesOverARackCorrection_OnceEachSettingItChangedWasChangedSince()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 102.5m))).EnsureSuccessStatusCode();
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, RackSettings.None with { SquatRackHeight = 12 }, RackTestApi.All))).EnsureSuccessStatusCode();
        RackSettings since = RackSettings.None with { SquatRackHeight = 14 };
        await RackTestApi.ChangeAllAsync(_operator, meet, lifters[0].Slug, since);

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        PlatformState state = await ReadAsync(meet);

        // Assert
        state.Current!.Weight.ShouldBe(100m);
        state.Table.ShouldHaveSingleItem().Settings.ShouldBe(since);
        (await ActionsAsync(lifters[0].ParticipationId)).Single(a => a.Kind == PlatformActionKind.CorrectRack).UndoneAt.ShouldBeNull();
    }

    [Fact]
    public async Task Undo_PassesOverARackCorrection_WhenTheMeetNoLongerContestsTheLiftOfARestoredSetting()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await RackTestApi.ChangeAllAsync(_operator, meet, lifters[0].Slug, RackSettings.None with { SquatRackHeight = 10 });
        (await PostAsync(meet, "corrections/rack", new CorrectRackCommand(lifters[0].ParticipationId, RackSettings.None with { SquatRackHeight = 12 }, RackTestApi.All))).EnsureSuccessStatusCode();
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 0, meetTypeId: (int)MeetCategory.Benchpress);

        // Act
        HttpResponseMessage response = await UndoAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe(ErrorCodes.PlatformsNothingToUndo);
        (await SettingsAsync(meet, lifters[0])).SquatRackHeight.ShouldBe(12);
    }

    [Fact]
    public async Task Undo_PassesOverTheActionOfALifterNoLongerOnThePlatform()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[1].ParticipationId, Discipline.Squat, 1, 112.5m))).EnsureSuccessStatusCode();
        (await RequestWeightAsync(meet, new RequestWeightCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 102.5m))).EnsureSuccessStatusCode();
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifters[0].Slug], null), CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await UndoAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(meet)).Current!.Weight.ShouldBe(110m);
    }

    [Fact]
    public async Task Undo_PassesOverACorrectionOfAnAttemptDeletedOnTheResultsPage()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: false)).EnsureSuccessStatusCode();
        (await PostAsync(meet, "corrections/attempts", new CorrectAttemptCommand(lifters[0].ParticipationId, Discipline.Squat, 1, 100m, Good: true))).EnsureSuccessStatusCode();
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        (await _admin.DeleteAsync($"/meets/{meetId}/participants/{lifters[0].ParticipationId}/attempts/{(int)Discipline.Squat}/1", CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await UndoAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        List<PlatformAction> actions = await ActionsAsync(lifters[0].ParticipationId);
        actions.Single(a => a.Kind == PlatformActionKind.Mark).UndoneAt.ShouldNotBeNull();
        actions.Single(a => a.Kind == PlatformActionKind.CorrectAttempt).UndoneAt.ShouldBeNull();
    }

    [Fact]
    public async Task Undo_ReturnsConflict_WhenNothingIsLeftToUndo()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);

        // Act
        HttpResponseMessage response = await UndoAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe(ErrorCodes.PlatformsNothingToUndo);
    }

    [Theory]
    [InlineData(PlatformActionKind.Mark, 1, 100.0, false)]
    [InlineData(PlatformActionKind.Weight, 1, 102.5, null)]
    [InlineData(PlatformActionKind.BarReady, 1, null, null)]
    [InlineData(PlatformActionKind.LiftStarted, 1, null, null)]
    [InlineData(PlatformActionKind.Skip, 1, null, null)]
    [InlineData(PlatformActionKind.Withdraw, null, null, null)]
    [InlineData(PlatformActionKind.Resume, null, null, null)]
    [InlineData(PlatformActionKind.ExtraAttempt, 1, null, null)]
    [InlineData(PlatformActionKind.CorrectAttempt, 1, 105.0, true)]
    [InlineData(PlatformActionKind.CorrectRack, null, null, null)]
    public async Task State_HasTheNewestAction_AsTheOneToUndo(PlatformActionKind kind, int? round, double? weight, bool? good)
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        string name = (await ReadAsync(meet)).Current.ShouldNotBeNull().Name;

        // Act
        (await ActAsync(meet, kind)).EnsureSuccessStatusCode();
        PlatformState state = await ReadAsync(meet);

        // Assert
        PlatformAction newest = (await ActionsAsync(lifters[0].ParticipationId))[^1];
        state.Undo.ShouldBe(new PlatformUndoAction(newest.PlatformActionId, kind, name, (short?)round, (decimal?)weight, good));
    }

    [Fact]
    public async Task State_HasNoActionToUndo_BeforeTheFirstAndAfterTheLastIsUndone()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        PlatformState before = await ReadAsync(meet);
        (await ActAsync(meet, PlatformActionKind.BarReady)).EnsureSuccessStatusCode();

        // Act
        (await UndoAsync(meet)).EnsureSuccessStatusCode();
        PlatformState after = await ReadAsync(meet);

        // Assert
        before.Undo.ShouldBeNull();
        after.Undo.ShouldBeNull();
    }

    [Fact]
    public async Task State_HasNoActionToUndo_WhenTheOnlyOneCannotBeUndone()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 120m]], groups: 1);
        (await ActAsync(meet, PlatformActionKind.Weight)).EnsureSuccessStatusCode();
        PlatformUndoAction? before = (await ReadAsync(meet)).Undo;

        // Act
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifters[0].Slug], null), CancellationToken.None)).EnsureSuccessStatusCode();

        // Assert
        before.ShouldNotBeNull();
        (await ReadAsync(meet)).Undo.ShouldBeNull();
    }

    [Fact]
    public async Task State_HasNoActionToUndo_OnTheDayAfterItWasMade()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        DateOnly today = NominationTestApi.Today;
        await PreparationTestApi.MoveMeetAsync(_admin, meet, today, today.AddDays(1));
        (await ActAsync(meet, PlatformActionKind.Weight)).EnsureSuccessStatusCode();
        await using WebApplicationFactory<Program> factory = LateSessionTestApi.FactoryAt(fixture, LateSessionTestApi.Today(0, 0).AddDays(1));
        using HttpClient tomorrow = factory.CreateClient();

        // Act
        PlatformState onTheDay = await ReadAsync(meet);
        PlatformState dayAfter = (await tomorrow.GetFromJsonAsync<PlatformState>(Url(meet, string.Empty), CancellationToken.None))!;

        // Assert
        onTheDay.Undo.ShouldNotBeNull();
        dayAfter.Undo.ShouldBeNull();
    }

    [Fact]
    public async Task Undo_RefusesAnOlderAction_AndChangesNothing()
    {
        // Arrange
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await ActAsync(meet, PlatformActionKind.Weight)).EnsureSuccessStatusCode();
        int older = (await ReadAsync(meet)).Undo.ShouldNotBeNull().PlatformActionId;
        (await ActAsync(meet, PlatformActionKind.BarReady)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await UndoAsync(meet, older);

        // Assert
        await ShouldRefuseUndoAsync(response, ErrorCodes.PlatformsUndoNotNewest);
        PlatformState state = await ReadAsync(meet);
        state.Current!.Weight.ShouldBe(102.5m);
        state.Clock.ShouldNotBeNull();
        (await ActionsAsync(lifters[0].ParticipationId)).ShouldAllBe(a => a.UndoneAt == null);
    }

    [Fact]
    public async Task Undo_RefusesAnActionAlreadyUndone_AndKeepsTheOneBefore()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await ActAsync(meet, PlatformActionKind.Weight)).EnsureSuccessStatusCode();
        (await ActAsync(meet, PlatformActionKind.BarReady)).EnsureSuccessStatusCode();
        int newest = (await ReadAsync(meet)).Undo.ShouldNotBeNull().PlatformActionId;
        (await UndoAsync(meet, newest)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await UndoAsync(meet, newest);

        // Assert
        await ShouldRefuseUndoAsync(response, ErrorCodes.PlatformsUndoNotNewest);
        PlatformState state = await ReadAsync(meet);
        state.Current!.Weight.ShouldBe(102.5m);
        state.Undo.ShouldNotBeNull().Kind.ShouldBe(PlatformActionKind.Weight);
    }

    [Fact]
    public async Task Undo_TakesBackTheOneBefore_WithTheIdOfTheNewState()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await ActAsync(meet, PlatformActionKind.Weight)).EnsureSuccessStatusCode();
        (await ActAsync(meet, PlatformActionKind.BarReady)).EnsureSuccessStatusCode();
        (await UndoAsync(meet, (await ReadAsync(meet)).Undo.ShouldNotBeNull().PlatformActionId)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await UndoAsync(meet, (await ReadAsync(meet)).Undo.ShouldNotBeNull().PlatformActionId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(meet)).Current!.Weight.ShouldBe(100m);
    }

    [Fact]
    public async Task Undo_SaysNothingIsLeft_ForTheIdOfTheLastActionUndone()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await ActAsync(meet, PlatformActionKind.BarReady)).EnsureSuccessStatusCode();
        int only = (await ReadAsync(meet)).Undo.ShouldNotBeNull().PlatformActionId;
        (await UndoAsync(meet, only)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await UndoAsync(meet, only);

        // Assert
        await ShouldRefuseUndoAsync(response, ErrorCodes.PlatformsNothingToUndo);
    }

    [Fact]
    public async Task Undo_WithoutABody_IsRefused_AndChangesNothing()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        (await ActAsync(meet, PlatformActionKind.BarReady)).EnsureSuccessStatusCode();

        // In Development, which the tests run in, the framework throws on a missing body instead of answering 400.
        await using WebApplicationFactory<Program> factory = fixture.Factory!.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false)));
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = _operator.DefaultRequestHeaders.Authorization;

        // Act
        HttpResponseMessage response = await client.PostAsJsonAsync<UndoCommand?>(Url(meet, "undo"), null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadAsync(meet)).Clock.ShouldNotBeNull();
    }

    [Fact]
    public async Task State_OffersAnExtraAttempt_InTheCurrentRound()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 130m]], groups: 1);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        PlatformState state = await ReadFromStreamAsync(meet);

        // Assert
        ExtraAttempts(state).ShouldBe([(Discipline.Squat, 1, true)]);
    }

    [Fact]
    public async Task State_OffersAnExtraAttempt_InTheRoundJustFinished_BeforeTheNextHasAMark()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 130m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Squat, 2);

        // Act
        PlatformState state = await ReadFromStreamAsync(meet);

        // Assert
        ExtraAttempts(state).ShouldBe([(Discipline.Squat, 1, true), (Discipline.Squat, 1, true)]);
    }

    [Fact]
    public async Task State_NoLongerOffersAnExtraAttempt_InTheRoundFinished_OnceTheNextHasAMark()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m], [110m, 60m, 130m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Squat, 2);
        (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();

        // Act
        PlatformState state = await ReadFromStreamAsync(meet);

        // Assert
        ExtraAttempts(state).ShouldBe([(Discipline.Squat, 1, false), (Discipline.Squat, 2, true), (Discipline.Squat, 1, false)]);
    }

    [Fact]
    public async Task State_OffersAnExtraAttempt_InTheLastRoundOfALift_BeforeTheNextLiftHasAMark()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Bench, 1);

        // Act
        PlatformState state = await ReadFromStreamAsync(meet);

        // Assert
        ExtraAttempts(state).ShouldBe([(Discipline.Squat, 1, false), (Discipline.Squat, 2, false), (Discipline.Squat, 3, true)]);
    }

    [Fact]
    public async Task State_NoLongerOffersAnExtraAttempt_InTheLastRoundOfALift_OnceTheNextLiftHasAMark()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Bench, 2);

        // Act
        PlatformState state = await ReadFromStreamAsync(meet);

        // Assert
        ExtraAttempts(state).Where(a => a.Discipline == Discipline.Squat).Select(a => a.Offered).ShouldBe([false, false, false]);
    }

    [Fact]
    public async Task State_OffersNoExtraAttempt_InAnEarlierLift()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[100m, 60m, 120m]], groups: 1);
        await MarkUntilAsync(meet, Discipline.Deadlift, 2);

        // Act
        PlatformState state = await ReadFromStreamAsync(meet);

        // Assert
        ExtraAttempts(state).Where(a => a.Discipline != Discipline.Deadlift).Select(a => a.Offered).ShouldBe([false, false, false, false, false, false]);
    }

    [Fact]
    public async Task State_OffersAnExtraAttempt_InTheLastRound_OnceThePlatformIsFinished()
    {
        // Arrange
        (string meet, _) = await RunningMeetAsync([[60m]], groups: 1, MeetCategory.Benchpress);
        for (int i = 0; i < 3; i++)
        {
            (await MarkAsync(meet, await ReadAsync(meet), good: true)).EnsureSuccessStatusCode();
        }

        // Act
        PlatformState state = await ReadFromStreamAsync(meet);

        // Assert
        state.Position.ShouldBeNull();
        ExtraAttempts(state).ShouldBe([(Discipline.Bench, 1, false), (Discipline.Bench, 2, false), (Discipline.Bench, 3, true)]);
    }

    private static string Url(string meet, string action) => $"/meets/{meet}/platforms/1/{action}";

    private static LiftCommand Slot(PlatformState state) =>
        new(state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round);

    // Every marked attempt on the platform, lifter by lifter in lifting group and lot order.
    private static IEnumerable<(Discipline Discipline, int Round, bool Offered)> ExtraAttempts(PlatformState state) =>
        state.Table.Concat(state.OtherGroups.SelectMany(g => g.Rows))
            .SelectMany(r => r.Marked)
            .Select(a => (a.Discipline, (int)a.Round, a.ExtraAttemptOffered));

    private static async Task ShouldWarnAsync(HttpResponseMessage response, string message)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse error = (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!;
        error.Code.ShouldBe(ErrorCodes.PlatformsWeightBreaksRule);
        error.Description.ShouldBe(message);
    }

    private static async Task ShouldRefuseUndoAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe(code);
    }

    private Task<HttpResponseMessage> UndoAsync(string meet) => LivePlatformTestApi.UndoAsync(_operator, meet);

    private Task<HttpResponseMessage> UndoAsync(string meet, int platformActionId) => LivePlatformTestApi.UndoAsync(_operator, meet, platformActionId);

    // Makes an action of the kind for the current lifter, after what the kind needs to come before it.
    private async Task<HttpResponseMessage> ActAsync(string meet, PlatformActionKind kind)
    {
        LiftCommand slot = Slot(await ReadAsync(meet));
        ParticipantCommand lifter = new(slot.ParticipationId);

        switch (kind)
        {
            case PlatformActionKind.Mark:
                return await PostAsync(meet, "marks", new MarkLiftCommand(slot.ParticipationId, slot.Discipline, slot.Round, Good: false));
            case PlatformActionKind.Weight:
                return await RequestWeightAsync(meet, new RequestWeightCommand(slot.ParticipationId, slot.Discipline, slot.Round, 102.5m));
            case PlatformActionKind.BarReady:
                return await PostAsync(meet, "bar-ready", slot);
            case PlatformActionKind.LiftStarted:
                (await PostAsync(meet, "bar-ready", slot)).EnsureSuccessStatusCode();
                return await PostAsync(meet, "lift-started", slot);
            case PlatformActionKind.Skip:
                return await PostAsync(meet, "skips", slot);
            case PlatformActionKind.Withdraw:
                return await PostAsync(meet, "withdrawals", lifter);
            case PlatformActionKind.Resume:
                (await PostAsync(meet, "withdrawals", lifter)).EnsureSuccessStatusCode();
                return await PostAsync(meet, "resumptions", lifter);
            case PlatformActionKind.ExtraAttempt:
                (await ActAsync(meet, PlatformActionKind.Mark)).EnsureSuccessStatusCode();
                return await PostAsync(meet, "extra-attempts", slot);
            case PlatformActionKind.CorrectAttempt:
                (await ActAsync(meet, PlatformActionKind.Mark)).EnsureSuccessStatusCode();
                return await PostAsync(meet, "corrections/attempts", new CorrectAttemptCommand(slot.ParticipationId, slot.Discipline, slot.Round, 105m, Good: true));
            case PlatformActionKind.CorrectRack:
                return await PostAsync(meet, "corrections/rack", new CorrectRackCommand(slot.ParticipationId, RackSettings.None with { SquatRackHeight = 12 }, RackTestApi.All));
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }
    }

    private Task<HttpResponseMessage> PostAsync<TCommand>(string meet, string action, TCommand command) =>
        _operator.PostAsJsonAsync(Url(meet, action), command, CancellationToken.None);

    // Marks every lift good until the platform reaches the lift and round.
    private async Task MarkUntilAsync(string meet, Discipline discipline, short round)
    {
        for (int i = 0; i < 30; i++)
        {
            PlatformState state = await ReadAsync(meet);

            if (state.Position!.Discipline == discipline && state.Position.Round == round)
            {
                return;
            }

            (await MarkAsync(meet, state, good: true)).EnsureSuccessStatusCode();
        }

        throw new InvalidOperationException("The platform did not reach the round.");
    }

    private async Task<List<PlatformAction>> ActionsAsync(int participationId)
    {
        using IServiceScope scope = fixture.Factory!.Services.CreateScope();
        ResultsDbContext db = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await db.Set<PlatformAction>().AsNoTracking().Where(a => a.ParticipationId == participationId).OrderBy(a => a.PlatformActionId).ToListAsync(CancellationToken.None);
    }

    private async Task<decimal> SquatAsync(int participationId)
    {
        using IServiceScope scope = fixture.Factory!.Services.CreateScope();
        ResultsDbContext db = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await db.Set<Participation>().Where(p => p.ParticipationId == participationId).Select(p => p.Squat).SingleAsync(CancellationToken.None);
    }

    private Task<HttpResponseMessage> MarkAsync(string meet, PlatformState state, bool good) =>
        _operator.PostAsJsonAsync(Url(meet, "marks"), new MarkLiftCommand(state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round, good), CancellationToken.None);

    // The same request sent when the API's clock shows the given time.
    private async Task<HttpResponseMessage> RequestWeightAtAsync(string meet, RequestWeightCommand command, DateTime now)
    {
        ManualTimeProvider clock = new();
        clock.Advance(new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)) - clock.GetUtcNow());
        await using WebApplicationFactory<Program> factory = fixture.Factory!.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<TimeProvider>(clock);
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, options => { });
        }));
        using HttpClient client = factory.CreateClient();
        HttpResponseMessage response = await client.PostAsJsonAsync(Url(meet, "requested-weights"), command, CancellationToken.None);
        await response.Content.LoadIntoBufferAsync(CancellationToken.None);
        return response;
    }

    private Task<HttpResponseMessage> RequestWeightAsync(string meet, RequestWeightCommand command) =>
        _operator.PostAsJsonAsync(Url(meet, "requested-weights"), command, CancellationToken.None);

    private async Task<PlatformState> ReadAsync(string meet)
    {
        HttpResponseMessage response = await _operator.GetAsync(Url(meet, string.Empty), CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PlatformState>(CancellationToken.None))!;
    }

    private async Task<PlatformState> ReadFromStreamAsync(string meet)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        using HttpRequestMessage request = new(HttpMethod.Get, Url(meet, "stream"));
        using HttpResponseMessage response = await _operator.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using Stream body = await response.Content.ReadAsStreamAsync(timeout.Token);
        await using IAsyncEnumerator<SseItem<string>> events = SseParser.Create(body).EnumerateAsync(timeout.Token).GetAsyncEnumerator(timeout.Token);
        (await events.MoveNextAsync()).ShouldBeTrue();
        return JsonSerializer.Deserialize<PlatformState>(events.Current.Data, JsonSerializerOptions.Web)!;
    }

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

    private async Task<WeighInLifter> WeighInLifterAsync(string meet, Lifter lifter)
    {
        MeetWeighIn weighIn = (await _operator.GetFromJsonAsync<MeetWeighIn>($"/meets/{meet}/preparation/weigh-in", CancellationToken.None))!;
        return weighIn.Groups.SelectMany(g => g.Lifters).Concat(weighIn.Unplaced).Single(l => l.AthleteSlug == lifter.Slug);
    }

    private async Task<RackSettings> SettingsAsync(string meet, Lifter lifter) => (await RackTestApi.ReadLifterAsync(_operator, meet, lifter.Slug)).Settings;

    // The settings on the lifter's registration, which the racks list once the participation is removed.
    private async Task<RackSettings> RegistrationSettingsAsync(string meet, Lifter lifter)
    {
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        (await _admin.DeleteAsync($"/meets/{meetId}/participants/{lifter.ParticipationId}", CancellationToken.None)).EnsureSuccessStatusCode();
        RackLifter waiting = await RackTestApi.ReadLifterAsync(_operator, meet, lifter.Slug);
        waiting.IsWeighedIn.ShouldBeFalse();
        return waiting.Settings;
    }

    // A lifter without a registration, added on the results page and placed in the meet's only group.
    private async Task<Lifter> AddUnregisteredLifterAsync(string meet)
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string slug = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (await NominationTestApi.WeighInAsync(_admin, meet, slug, 80m)).EnsureSuccessStatusCode();
        int groupId = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions.Single().Groups.Single().GroupId;
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([slug], groupId), CancellationToken.None)).EnsureSuccessStatusCode();
        int participationId = (await WeighInLifterAsync(meet, new Lifter(slug, 0))).ParticipationId!.Value;
        return new Lifter(slug, participationId);
    }

    // A meet ongoing today with one platform. Each lifter is weighed in with the given openers, in lift order; with two
    // groups the second lifter lifts in group 2, and lot numbers follow the lifters' order.
    private async Task<(string Meet, List<Lifter> Lifters)> RunningMeetAsync(decimal[][] openers, int groups, MeetCategory category = MeetCategory.Powerlifting)
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, meetTypeId: (int)category);
        List<(string Slug, decimal Limit)> registered = [];

        for (int i = 0; i < openers.Length; i++)
        {
            string slug = await NominationTestApi.CreateLifterAsync(_admin, clubId);
            (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, slug);
            registered.Add((slug, limit));
        }

        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10, meetTypeId: (int)category);
        (await _operator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None)).EnsureSuccessStatusCode();
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();

        for (int i = 0; i < registered.Count; i++)
        {
            (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lots/{registered[i].Slug}", new CorrectLotNumberCommand(100 + i), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        if (groups == 2)
        {
            MeetPreparation preparation = (await _operator.GetFromJsonAsync<MeetPreparation>($"/meets/{meet}/preparation/", CancellationToken.None))!;
            HttpResponseMessage added = await _operator.PostAsJsonAsync($"/meets/{meet}/preparation/groups", new AddGroupCommand(preparation.Platforms[0].PlatformId), CancellationToken.None);
            added.EnsureSuccessStatusCode();
            int groupId = await added.Content.ReadFromJsonAsync<int>(CancellationToken.None);
            (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([registered[1].Slug], groupId), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 0, meetTypeId: (int)category);

        IReadOnlyList<Discipline> lifts = category.GetDisciplines();
        List<Lifter> lifters = [];

        for (int i = 0; i < registered.Count; i++)
        {
            (string slug, decimal limit) = registered[i];
            List<Opener> lifterOpeners = [.. openers[i].Select((weight, lift) => new Opener(lifts[lift], weight))];
            (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/weigh-in/{slug}", new WeighInCommand(limit - 1m, lifterOpeners, Confirmed: true), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        MeetWeighIn weighIn = (await _operator.GetFromJsonAsync<MeetWeighIn>($"/meets/{meet}/preparation/weigh-in", CancellationToken.None))!;
        Dictionary<string, int> participations = weighIn.Groups.SelectMany(g => g.Lifters).ToDictionary(l => l.AthleteSlug, l => l.ParticipationId!.Value);

        foreach ((string slug, _) in registered)
        {
            lifters.Add(new Lifter(slug, participations[slug]));
        }

        return (meet, lifters);
    }

    // Three groups of one lifter each, two in the first session and one in the second; the lifters are in lifting order.
    // The oldest group lifts last, so the order in which the groups were made is not the lifting order.
    private async Task<(string Meet, List<Lifter> Lifters)> RunningMeetInTwoSessionsAsync()
    {
        (string meet, List<Lifter> lifters) = await RunningMeetAsync([[100m, 60m, 120m], [80m, 50m, 100m], [90m, 55m, 110m]], groups: 2);
        PreparationSession first = (await PreparationTestApi.ReadAsync(_operator, meet)).Sessions[0];
        PreparationGroup oldest = first.Groups[0];
        (await PreparationTestApi.ChangeGroupAsync(_operator, meet, oldest.GroupId, oldest.PlatformId, sessionId: null)).EnsureSuccessStatusCode();
        int added = await PreparationTestApi.AddGroupAsync(_operator, meet, oldest.PlatformId);
        (await PreparationTestApi.ChangeGroupAsync(_operator, meet, added, oldest.PlatformId, first.SessionId)).EnsureSuccessStatusCode();
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifters[2].Slug], added), CancellationToken.None)).EnsureSuccessStatusCode();

        return (meet, [lifters[1], lifters[2], lifters[0]]);
    }

    private sealed record class Lifter(string Slug, int ParticipationId);
}
