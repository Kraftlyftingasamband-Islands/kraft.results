using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

[Collection(nameof(NominationsCollection))]
public sealed class MeetScheduleTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int StartsInDays = 10;

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _operator = fixture.Factory!.CreateClient();
    private readonly HttpClient _visitor = fixture.Factory!.CreateClient();

    private static DateOnly MeetDate => NominationTestApi.Today.AddDays(StartsInDays);

    public async ValueTask InitializeAsync() => await PreparationTestApi.SignInAsOperatorAsync(_operator);

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _operator.Dispose();
        _visitor.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ChangeSession_GivesTheSessionsTimesAndTheLaterGroupsEstimatedStart()
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();
        PreparationSession before = (await ReadPreparationAsync(meet)).Sessions.ShouldHaveSingleItem();

        // Act
        HttpResponseMessage response = await ChangeSessionAsync(meet, before, new TimeOnly(9, 0));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation after = await ReadPreparationAsync(meet);

        // One lifter takes 10 minutes a lift, so the second group starts at 11:10 and the third lift ends 12:20.
        PreparationSession session = after.Sessions.ShouldHaveSingleItem();
        (session.WeighInFrom, session.IsWeighInSuggested, session.WeighInTo, session.StartsAt, session.ExpectedEnd)
            .ShouldBe((At(9, 0), false, At(10, 30), At(11, 0), At(12, 20)));
        session.Groups.Select(g => g.EstimatedStart).ShouldBe([null, At(11, 10)]);
        after.ExpectedEnd.ShouldBe(At(12, 20));
    }

    [Fact]
    public async Task ChangeSession_MovesEveryTime_WhenTheWeighInChanges()
    {
        // Arrange
        string meet = await TimedMeetAsync();
        PreparationSession before = (await ReadPreparationAsync(meet)).Sessions[0];

        // Act
        HttpResponseMessage response = await ChangeSessionAsync(meet, before, new TimeOnly(10, 0));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        PreparationSession after = (await ReadPreparationAsync(meet)).Sessions[0];
        after.WeighInTo.ShouldBe(At(11, 30));
        after.StartsAt.ShouldBe(At(12, 0));
        after.Groups[1].EstimatedStart.ShouldBe(At(12, 10));
    }

    [Fact]
    public async Task ASessionWithoutATypedTime_FollowsTheExpectedEndOfTheOneBefore()
    {
        // Arrange
        string meet = await MeetWithTwoSessionsAsync();

        // Act
        await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[0], new TimeOnly(9, 0));

        // Assert: a group alone in its session lifts 10 minutes a lift with 20-minute breaks, so session 1 ends 12:10.
        MeetPreparation after = await ReadPreparationAsync(meet);
        PreparationSession second = after.Sessions[1];
        (second.WeighInFrom, second.IsWeighInSuggested, second.WeighInTo, second.StartsAt).ShouldBe((At(11, 0), true, At(12, 30), At(13, 0)));
        after.ExpectedEnd.ShouldBe(At(14, 10));

        await ChangeSessionAsync(meet, after.Sessions[0], new TimeOnly(10, 0));
        (await ReadPreparationAsync(meet)).Sessions[1].WeighInFrom.ShouldBe(At(12, 0));
    }

    [Fact]
    public async Task ASuggestedTime_FollowsLiftersWhoLeaveTheSessionBefore()
    {
        // Arrange
        string meet = await MeetWithTwoSessionsAsync();
        await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[0], new TimeOnly(9, 0));
        string lifter = (await ReadPreparationAsync(meet)).Sessions[0].Groups[0].Lifters[0].AthleteSlug;

        // Act
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifter], null), CancellationToken.None)).EnsureSuccessStatusCode();

        // Assert
        MeetPreparation after = await ReadPreparationAsync(meet);
        after.Sessions[0].ExpectedEnd.ShouldBe(At(11, 0));
        after.Sessions[1].WeighInFrom.ShouldBe(At(9, 30));
    }

    [Fact]
    public async Task ATypedTime_StaysWhenTheSessionBeforeChanges_AndFollowsAgainOnceCleared()
    {
        // Arrange
        string meet = await MeetWithTwoSessionsAsync();
        await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[0], new TimeOnly(9, 0));
        await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[1], new TimeOnly(14, 0));

        // Act
        await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[0], new TimeOnly(10, 0));

        // Assert
        PreparationSession typed = (await ReadPreparationAsync(meet)).Sessions[1];
        (typed.WeighInFrom, typed.IsWeighInSuggested).ShouldBe((At(14, 0), false));

        (await ChangeSessionAsync(meet, typed, null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        PreparationSession cleared = (await ReadPreparationAsync(meet)).Sessions[1];
        (cleared.WeighInFrom, cleared.IsWeighInSuggested).ShouldBe((At(12, 0), true));
    }

    [Fact]
    public async Task ASessionStartsTogetherOnEveryPlatform_AndEndsWithTheLastOfThem()
    {
        // Arrange
        string meet = await TimedMeetAsync();
        PreparationSession before = (await ReadPreparationAsync(meet)).Sessions[0];
        int secondPlatform = await PreparationTestApi.AddPlatformAsync(_operator, meet);

        // Act
        (await PreparationTestApi.ChangeGroupAsync(_operator, meet, before.Groups[1].GroupId, secondPlatform, before.SessionId)).EnsureSuccessStatusCode();

        // Assert
        PreparationSession after = (await ReadPreparationAsync(meet)).Sessions.ShouldHaveSingleItem();
        after.StartsAt.ShouldBe(At(11, 0));
        after.Groups.ShouldAllBe(g => g.EstimatedStart == null);
        after.ExpectedEnd.ShouldBe(At(12, 10));
    }

    [Fact]
    public async Task AnEmptyGroup_TakesNoTime_AndLeavesTheBreakAtTwentyMinutes()
    {
        // Arrange
        string meet = await TimedMeetAsync();
        string lifter = (await ReadPreparationAsync(meet)).Sessions[0].Groups[0].Lifters[0].AthleteSlug;

        // Act
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifter], null), CancellationToken.None)).EnsureSuccessStatusCode();

        // Assert
        PreparationSession after = (await ReadPreparationAsync(meet)).Sessions[0];
        after.Groups.ShouldAllBe(g => g.EstimatedStart == null);
        after.ExpectedEnd.ShouldBe(At(12, 10));
    }

    [Fact]
    public async Task ChangeSession_GivesNoSuggestion_ToTheFirstSessionOfAnotherDay()
    {
        // Arrange
        string meet = await TwoDayMeetWithTwoSessionsAsync();
        MeetPreparation before = await ReadPreparationAsync(meet);
        await ChangeSessionAsync(meet, before.Sessions[0], new TimeOnly(9, 0));

        // Act
        HttpResponseMessage response = await PreparationTestApi.ChangeSessionAsync(_operator, meet, before.Sessions[1].SessionId, MeetDate.AddDays(1), null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation after = await ReadPreparationAsync(meet);
        after.Days.ShouldBe([MeetDate, MeetDate.AddDays(1)]);
        after.Sessions[1].Day.ShouldBe(MeetDate.AddDays(1));
        after.Sessions[1].WeighInFrom.ShouldBeNull();
        after.Sessions[1].StartsAt.ShouldBeNull();
        after.Sessions[1].ExpectedEnd.ShouldBeNull();
    }

    [Fact]
    public async Task ChangeSession_NumbersSessionsAndGroupsByDay_WhenTheFirstMovesToTheSecondDay()
    {
        // Arrange
        string meet = await TwoDayMeetWithTwoSessionsAsync();
        MeetPreparation before = await ReadPreparationAsync(meet);

        // Act
        HttpResponseMessage response = await PreparationTestApi.ChangeSessionAsync(_operator, meet, before.Sessions[0].SessionId, MeetDate.AddDays(1), new TimeOnly(9, 0));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation after = await ReadPreparationAsync(meet);
        PreparationTestApi.ShouldBeLayout(after, [before.Sessions[1].Groups[0].GroupId], [before.Sessions[0].Groups[0].GroupId]);
        after.Sessions[1].WeighInFrom.ShouldBe(At(9, 0).AddDays(1));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task ChangeSession_ReturnsBadRequest_ForADayOutsideTheMeet(int days)
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();
        int sessionId = (await ReadPreparationAsync(meet)).Sessions[0].SessionId;

        // Act
        HttpResponseMessage response = await PreparationTestApi.ChangeSessionAsync(_operator, meet, sessionId, MeetDate.AddDays(days), null);

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.BadRequest, "Preparation.DayOutsideMeet");
    }

    [Theory]
    [InlineData(1, 9, 0)]
    [InlineData(1, 8, 0)]
    [InlineData(0, 14, 0)]
    [InlineData(0, 15, 0)]
    public async Task ChangeSession_ReturnsBadRequest_ForATimeOutOfOrderWithTheSessionNextToIt(int session, int hour, int minute)
    {
        // Arrange
        string meet = await MeetWithTwoSessionsAsync();
        await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[0], new TimeOnly(9, 0));
        await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[1], new TimeOnly(14, 0));

        // Act
        HttpResponseMessage response = await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[session], new TimeOnly(hour, minute));

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.BadRequest, "Preparation.SessionsOutOfOrder");
        (await ReadPreparationAsync(meet)).Sessions.Select(s => s.WeighInFrom).ShouldBe([At(9, 0), At(14, 0)]);
    }

    [Fact]
    public async Task ChangeSession_ReturnsBadRequest_ForATimeNotAfterTheSuggestedOneBefore()
    {
        // Arrange: session 1 is typed, session 2 suggested at 11:00 and session 3 typed.
        string meet = await MeetWithTwoSessionsAsync();
        MeetPreparation before = await ReadPreparationAsync(meet);
        await PreparationTestApi.AddGroupsAsync(_operator, meet, before.Platforms[0].PlatformId, 2);
        await ChangeSessionAsync(meet, before.Sessions[0], new TimeOnly(9, 0));

        // Act
        HttpResponseMessage response = await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[2], new TimeOnly(10, 30));

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.BadRequest, "Preparation.SessionsOutOfOrder");
    }

    [Fact]
    public async Task ChangeSession_SavesATimeThatStartsLiftingBeforeTheSessionBeforeEnds()
    {
        // Arrange
        string meet = await MeetWithTwoSessionsAsync();
        await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[0], new TimeOnly(9, 0));

        // Act
        HttpResponseMessage response = await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[1], new TimeOnly(9, 30));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadPreparationAsync(meet)).Sessions[1].StartsAt.ShouldBe(At(11, 30));
    }

    [Fact]
    public async Task ChangeSession_ReturnsNotFound_ForASessionOfAnotherMeet()
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();
        PreparationSession other = (await ReadPreparationAsync(await MeetWithTwoGroupsAsync())).Sessions[0];

        // Act
        HttpResponseMessage response = await ChangeSessionAsync(meet, other, new TimeOnly(9, 0));

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.NotFound, "Preparation.SessionNotFound");
    }

    [Fact]
    public async Task ChangeSession_ReturnsConflict_ForAnInternationalMeet()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null, isInternational: true);

        // Act
        HttpResponseMessage response = await PreparationTestApi.ChangeSessionAsync(_admin, meet, 1, NominationTestApi.Today.AddDays(30), null);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.InternationalMeet");
    }

    [Fact]
    public async Task ChangeSession_ReturnsUnauthorized_ToAVisitor_AndForbidden_ToAUserWithoutTheRole()
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();
        PreparationSession session = (await ReadPreparationAsync(meet)).Sessions[0];
        using HttpClient user = fixture.CreateNonAdminAuthorizedHttpClient();

        // Act
        HttpResponseMessage visitor = await PreparationTestApi.ChangeSessionAsync(_visitor, meet, session.SessionId, session.Day, null);
        HttpResponseMessage withoutRole = await PreparationTestApi.ChangeSessionAsync(user, meet, session.SessionId, session.Day, null);

        // Assert
        visitor.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        withoutRole.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ChangeSession_ReturnsConflict_WhenSomeoneElseChangesTheSessionsAtTheSameTime()
    {
        // Arrange: another change holds the groups, so the request waits for it with the sessions read.
        string meet = await MeetWithTwoGroupsAsync();
        PreparationSession session = (await ReadPreparationAsync(meet)).Sessions[0];
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        DatabaseFacade database = scope.ServiceProvider.GetRequiredService<ResultsDbContext>().Database;
        await using IDbContextTransaction other = await database.BeginTransactionAsync(CancellationToken.None);
        await database.ExecuteSqlAsync($"SET DEADLOCK_PRIORITY HIGH; UPDATE dbo.LiftingGroups SET Number = Number WHERE LiftingSessionId = {session.SessionId}", CancellationToken.None);

        // Act
        Task<HttpResponseMessage> request = ChangeSessionAsync(meet, session, new TimeOnly(9, 0));
        await database.ExecuteSqlAsync(
            $"WHILE NOT EXISTS (SELECT 1 FROM sys.dm_exec_requests WHERE blocking_session_id = @@SPID) WAITFOR DELAY '00:00:00.050'",
            CancellationToken.None);
        await database.ExecuteSqlAsync($"UPDATE dbo.LiftingSessions SET Number = Number WHERE LiftingSessionId = {session.SessionId}", CancellationToken.None);
        await other.CommitAsync(CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(await request, "Preparation.Changed");
    }

    [Fact]
    public async Task Publish_ReturnsConflict_WhileASessionWithLiftersHasNoWeighInStart()
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/schedule/publish", null, CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.SessionWithoutWeighIn");
    }

    [Fact]
    public async Task Publish_PublishesTheSchedule_WhenEverySessionHasATypedOrSuggestedWeighIn()
    {
        // Arrange
        string meet = await MeetWithTwoSessionsAsync();
        await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[0], new TimeOnly(9, 0));

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/schedule/publish", null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadScheduleAsync(_visitor, meet)).PublishedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Publish_NeedsNoTime_ForASessionOfEmptyGroups()
    {
        // Arrange
        string meet = await TwoDayMeetWithTwoSessionsAsync();
        MeetPreparation before = await ReadPreparationAsync(meet);
        await ChangeSessionAsync(meet, before.Sessions[0], new TimeOnly(9, 0));
        await PreparationTestApi.ChangeSessionAsync(_operator, meet, before.Sessions[1].SessionId, MeetDate.AddDays(1), null);
        string lifter = before.Sessions[1].Groups[0].Lifters[0].AthleteSlug;
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifter], null), CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/schedule/publish", null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetScheduleSession shown = (await ReadScheduleAsync(_visitor, meet)).Sessions.ShouldHaveSingleItem();
        shown.Number.ShouldBe(1);
    }

    [Fact]
    public async Task Publish_ReturnsConflict_WhileRegistrationIsOpen()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/schedule/publish", null, CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.RegistrationOpen");
    }

    [Fact]
    public async Task GetSchedule_ReturnsNotFound_ToAVisitorBeforePublishing()
    {
        // Arrange
        string meet = await TimedMeetAsync();

        // Act
        HttpResponseMessage response = await _visitor.GetAsync($"/meets/{meet}/schedule", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetSchedule_ReturnsTheUnpublishedSchedule_ToAMeetOperator()
    {
        // Arrange
        string meet = await TimedMeetAsync();

        // Act
        MeetSchedule schedule = await ReadScheduleAsync(_operator, meet);

        // Assert
        schedule.PublishedAt.ShouldBeNull();
        schedule.Sessions.ShouldHaveSingleItem().Groups.Count.ShouldBe(2);
    }

    [Fact]
    public async Task GetSchedule_ShowsEachSessionsTimesAndItsGroupsLifters_ToAVisitorOncePublished()
    {
        // Arrange
        string meet = await TimedMeetAsync();

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/schedule/publish", null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetSchedule schedule = await ReadScheduleAsync(_visitor, meet);
        schedule.PublishedAt.ShouldNotBeNull();
        schedule.UpdatedAt.ShouldBe(schedule.PublishedAt);
        schedule.PlatformCount.ShouldBe(1);
        schedule.Days.ShouldBe([MeetDate]);
        MeetScheduleSession session = schedule.Sessions.ShouldHaveSingleItem();
        (session.Number, session.Day, session.WeighInFrom, session.IsWeighInSuggested, session.WeighInTo, session.StartsAt, session.ExpectedEnd)
            .ShouldBe((1, MeetDate, At(9, 0), false, At(10, 30), At(11, 0), At(12, 20)));
        session.Groups[0].Lifts.ShouldBe([
            new MeetScheduleLift(Discipline.Squat, At(11, 0), IsEstimate: false),
            new MeetScheduleLift(Discipline.Bench, At(11, 30), IsEstimate: true),
            new MeetScheduleLift(Discipline.Deadlift, At(12, 0), IsEstimate: true),
        ]);
        session.Groups[1].Lifts.Select(l => l.StartsAt).ShouldBe([At(11, 10), At(11, 40), At(12, 10)]);
        session.Groups.ShouldAllBe(g => g.Lifters.Count == 1);
        session.Groups[0].Description.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task GetSchedule_HidesTheScheduleAgain_WhenPublishingIsUndone()
    {
        // Arrange
        string meet = await TimedMeetAsync();
        (await _operator.PostAsync($"/meets/{meet}/preparation/schedule/publish", null, CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _operator.DeleteAsync($"/meets/{meet}/preparation/schedule/publish", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _visitor.GetAsync($"/meets/{meet}/schedule", CancellationToken.None)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ChangeSession_MovesTheLastUpdatedStamp_OfAPublishedSchedule()
    {
        // Arrange
        string meet = await TimedMeetAsync();
        (await _operator.PostAsync($"/meets/{meet}/preparation/schedule/publish", null, CancellationToken.None)).EnsureSuccessStatusCode();
        MeetPreparation published = await ReadPreparationAsync(meet);

        // Act
        await ChangeSessionAsync(meet, published.Sessions[0], new TimeOnly(10, 0));

        // Assert
        MeetSchedule schedule = await ReadScheduleAsync(_visitor, meet);
        schedule.UpdatedAt.ShouldNotBeNull();
        schedule.UpdatedAt.Value.ShouldBeGreaterThan(published.ScheduleUpdatedAt!.Value);
        schedule.Sessions[0].StartsAt.ShouldBe(At(12, 0));
    }

    [Fact]
    public async Task UpdateMeet_MovesEverySession_ByTheDaysTheStartDateMoves()
    {
        // Arrange
        string meet = await TwoDayMeetWithTwoSessionsAsync();
        MeetPreparation before = await ReadPreparationAsync(meet);
        await ChangeSessionAsync(meet, before.Sessions[0], new TimeOnly(9, 0));
        await PreparationTestApi.ChangeSessionAsync(_operator, meet, before.Sessions[1].SessionId, MeetDate.AddDays(1), new TimeOnly(10, 0));

        // Act
        await PreparationTestApi.MoveMeetAsync(_admin, meet, MeetDate.AddDays(2), MeetDate.AddDays(3));

        // Assert
        (await ReadPreparationAsync(meet)).Sessions.Select(s => s.WeighInFrom).ShouldBe([At(9, 0).AddDays(2), At(10, 0).AddDays(3)]);
    }

    [Fact]
    public async Task UpdateMeet_PutsASessionOnTheNearestDay_AndMovesTheStamp_WhenOnlyTheEndDateChanges()
    {
        // Arrange
        string meet = await TwoDayMeetWithTwoSessionsAsync();
        MeetPreparation before = await ReadPreparationAsync(meet);
        await ChangeSessionAsync(meet, before.Sessions[0], new TimeOnly(9, 0));
        await PreparationTestApi.ChangeSessionAsync(_operator, meet, before.Sessions[1].SessionId, MeetDate.AddDays(1), new TimeOnly(9, 0));
        (await _operator.PostAsync($"/meets/{meet}/preparation/schedule/publish", null, CancellationToken.None)).EnsureSuccessStatusCode();
        DateTime publishedAt = (await ReadPreparationAsync(meet)).ScheduleUpdatedAt!.Value;

        // Act
        await PreparationTestApi.MoveMeetAsync(_admin, meet, MeetDate, MeetDate);

        // Assert: the clashing typed times are kept for the operator to correct.
        MeetPreparation after = await ReadPreparationAsync(meet);
        after.Sessions.Select(s => s.SessionId).ShouldBe(before.Sessions.Select(s => s.SessionId));
        after.Sessions.Select(s => s.WeighInFrom).ShouldBe([At(9, 0), At(9, 0)]);
        after.ScheduleUpdatedAt!.Value.ShouldBeGreaterThan(publishedAt);
    }

    [Fact]
    public async Task GetSchedule_MovesTheLaterSessionsStart_AfterALateMark_AndBackAfterUndo()
    {
        // Arrange: eight of session 1's lifts on time and the ninth at 12:40.
        (string meet, _) = await LateSessionTestApi.RunningMeetAsync(_admin, _operator, secondSessionPlatform: 1);
        await LateSessionTestApi.MarkAtAsync(fixture, _operator, meet, times: 8, LateSessionTestApi.Today(12, 0));
        MeetSchedule before = await ReadScheduleAsync(_operator, meet);

        // Act
        await LateSessionTestApi.MarkAtAsync(fixture, _operator, meet, times: 1, LateSessionTestApi.Today(12, 40));
        MeetSchedule late = await ReadScheduleAsync(_operator, meet);
        (await LivePlatformTestApi.UndoAsync(_operator, meet)).EnsureSuccessStatusCode();
        MeetSchedule undone = await ReadScheduleAsync(_operator, meet);

        // Assert
        before.Sessions[1].MovedStart.ShouldBeNull();
        MeetScheduleSession moved = late.Sessions[1];
        (moved.MovedStart, moved.IsMovedStartEstimate).ShouldBe((LateSessionTestApi.Today(13, 0), false));
        (moved.StartsAt, moved.WeighInFrom).ShouldBe((LateSessionTestApi.Today(12, 30), LateSessionTestApi.Today(10, 30)));
        late.UpdatedAt.ShouldBe(before.UpdatedAt);
        (await ReadPreparationAsync(meet)).Sessions[1].StartsAt.ShouldBe(LateSessionTestApi.Today(12, 30));
        undone.Sessions[1].MovedStart.ShouldBeNull();
    }

    [Fact]
    public async Task GetSchedule_ShowsTheAnnouncedStart_OnAnotherDayThanTheSessions()
    {
        // Arrange
        (string meet, _) = await LateSessionTestApi.RunningMeetAsync(_admin, _operator, secondSessionPlatform: 1);
        DateOnly today = NominationTestApi.Today;
        await PreparationTestApi.MoveMeetAsync(_admin, meet, today, today.AddDays(1));
        await LateSessionTestApi.MarkAtAsync(fixture, _operator, meet, times: 1, LateSessionTestApi.Today(12, 0));
        await using WebApplicationFactory<Program> factory = LateSessionTestApi.FactoryAt(fixture, LateSessionTestApi.Today(12, 0).AddDays(1));
        using HttpClient tomorrow = factory.CreateClient();

        // Act
        MeetSchedule onTheDay = await ReadScheduleAsync(_operator, meet);
        MeetSchedule dayAfter = await ReadScheduleAsync(tomorrow, meet);

        // Assert
        onTheDay.Sessions[1].MovedStart.ShouldBe(LateSessionTestApi.Today(13, 30));
        dayAfter.Sessions[1].MovedStart.ShouldBeNull();
        dayAfter.Sessions[1].StartsAt.ShouldBe(LateSessionTestApi.Today(12, 30));
    }

    [Fact]
    public async Task GetSchedule_FollowsTheMarks_OnADayWithOneSession()
    {
        // Arrange: one lifter alone on the platform lifts 10 minutes a lift with 20 minute breaks, from 11:00.
        string meet = await RunningMeetWithOneSessionAsync();

        // Act
        await LateSessionTestApi.MarkAtAsync(fixture, _operator, meet, times: 3, LateSessionTestApi.Today(11, 50));
        MeetScheduleSession during = (await ReadScheduleAsync(_operator, meet)).Sessions.ShouldHaveSingleItem();

        // Assert
        during.Groups[0].Lifts.ShouldBe([
            new MeetScheduleLift(Discipline.Bench, LateSessionTestApi.Today(12, 10), IsEstimate: true),
            new MeetScheduleLift(Discipline.Deadlift, LateSessionTestApi.Today(12, 40), IsEstimate: true),
        ]);
        during.ExpectedEnd.ShouldBe(LateSessionTestApi.Today(12, 50));
        during.StartsAt.ShouldBe(LateSessionTestApi.Today(11, 0));
    }

    [Fact]
    public async Task GetSchedule_ShowsNoLiftTimesAndNoExpectedEnd_AfterTheLastLift()
    {
        // Arrange
        string meet = await RunningMeetWithOneSessionAsync();

        // Act
        await LateSessionTestApi.MarkAtAsync(fixture, _operator, meet, times: 9, LateSessionTestApi.Today(12, 0));
        MeetScheduleSession after = (await ReadScheduleAsync(_operator, meet)).Sessions.ShouldHaveSingleItem();

        // Assert
        after.Groups[0].Lifts.ShouldBeEmpty();
        after.ExpectedEnd.ShouldBeNull();
    }

    [Fact]
    public async Task GetPreparation_GivesTheTimelineOfThePlan_BeforeAndAfterAMark()
    {
        // Arrange
        string meet = await RunningMeetWithOneSessionAsync();
        PreparationSession before = (await ReadPreparationAsync(meet)).Sessions.ShouldHaveSingleItem();

        // Act
        await LateSessionTestApi.MarkAtAsync(fixture, _operator, meet, times: 3, LateSessionTestApi.Today(11, 50));
        PreparationSession during = (await ReadPreparationAsync(meet)).Sessions.ShouldHaveSingleItem();

        // Assert
        PreparationLift[] planned = [
            new(Discipline.Squat, LateSessionTestApi.Today(11, 0), LateSessionTestApi.Today(11, 10)),
            new(Discipline.Bench, LateSessionTestApi.Today(11, 30), LateSessionTestApi.Today(11, 40)),
            new(Discipline.Deadlift, LateSessionTestApi.Today(12, 0), LateSessionTestApi.Today(12, 10)),
        ];
        before.Timelines.ShouldHaveSingleItem().Lifts.ShouldBe(planned);
        during.Timelines.ShouldHaveSingleItem().Lifts.ShouldBe(planned);
        during.AwardsUntil.ShouldBe(LateSessionTestApi.Today(12, 40));
    }

    [Fact]
    public async Task GetPreparation_GivesTheEarliestNextStart_AlsoBesideATypedTime()
    {
        // Arrange: session 1 is expected to end at 12:10.
        string meet = await MeetWithTwoSessionsAsync();
        await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[0], new TimeOnly(9, 0));

        // Act
        await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[1], new TimeOnly(14, 0));
        MeetPreparation after = await ReadPreparationAsync(meet);

        // Assert
        after.Sessions.Select(s => s.EarliestNextStart).ShouldBe([At(13, 0), null]);
        after.Sessions[0].AwardsUntil.ShouldBe(At(12, 40));
        after.Sessions[0].Timelines.ShouldHaveSingleItem().PlatformNumber.ShouldBe(1);
    }

    private static DateTime At(int hour, int minute) => MeetDate.ToDateTime(new TimeOnly(hour, minute));

    private static Task ShouldBeConflictAsync(HttpResponseMessage response, string code) =>
        PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, code);

    private static async Task<MeetSchedule> ReadScheduleAsync(HttpClient client, string meet)
    {
        HttpResponseMessage response = await client.GetAsync($"/meets/{meet}/schedule", CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MeetSchedule>(CancellationToken.None))!;
    }

    private Task<MeetPreparation> ReadPreparationAsync(string meet) => PreparationTestApi.ReadAsync(_operator, meet);

    private Task<HttpResponseMessage> ChangeSessionAsync(string meet, PreparationSession session, TimeOnly? weighInFrom) =>
        PreparationTestApi.ChangeSessionAsync(_operator, meet, session.SessionId, session.Day, weighInFrom);

    // Two groups in one session with its weigh-in from 9:00.
    private async Task<string> TimedMeetAsync()
    {
        string meet = await MeetWithTwoGroupsAsync();
        (await ChangeSessionAsync(meet, (await ReadPreparationAsync(meet)).Sessions[0], new TimeOnly(9, 0))).EnsureSuccessStatusCode();
        return meet;
    }

    // Two groups, each in a session of its own.
    private async Task<string> MeetWithTwoSessionsAsync()
    {
        string meet = await MeetWithTwoGroupsAsync();
        PreparationGroup second = (await ReadPreparationAsync(meet)).Sessions[0].Groups[1];
        (await PreparationTestApi.ChangeGroupAsync(_operator, meet, second.GroupId, second.PlatformId, sessionId: null)).EnsureSuccessStatusCode();
        return meet;
    }

    private async Task<string> TwoDayMeetWithTwoSessionsAsync()
    {
        string meet = await MeetWithTwoSessionsAsync();
        await PreparationTestApi.MoveMeetAsync(_admin, meet, MeetDate, MeetDate.AddDays(1));
        return meet;
    }

    // Two lifters registered while registration was open, the meet then moved so registration has closed, each lifter in
    // a group of their own on platform 1.
    private async Task<string> MeetWithTwoGroupsAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        List<string> lifters = [];

        for (int i = 0; i < 2; i++)
        {
            string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
            await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
            lifters.Add(lifter);
        }

        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: StartsInDays);
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();
        MeetPreparation proposed = await ReadPreparationAsync(meet);

        int secondGroup = await PreparationTestApi.AddGroupAsync(_operator, meet, proposed.Platforms[0].PlatformId);

        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifters[1]], secondGroup), CancellationToken.None))
            .EnsureSuccessStatusCode();

        return meet;
    }

    private async Task<string> RunningMeetWithOneSessionAsync()
    {
        (string meet, _) = await LivePlatformTestApi.RunningMeetAsync(_admin, _operator, [[100m, 60m, 120m]], groups: 1);
        PreparationSession session = (await ReadPreparationAsync(meet)).Sessions.ShouldHaveSingleItem();
        (await ChangeSessionAsync(meet, session, new TimeOnly(9, 0))).EnsureSuccessStatusCode();
        return meet;
    }
}
