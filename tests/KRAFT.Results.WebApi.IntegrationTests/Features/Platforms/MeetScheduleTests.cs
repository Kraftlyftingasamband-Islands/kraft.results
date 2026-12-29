using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

[Collection(nameof(NominationsCollection))]
public sealed class MeetScheduleTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int StartsInDays = 10;

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _operator = fixture.Factory!.CreateClient();
    private readonly HttpClient _visitor = fixture.Factory!.CreateClient();

    private static DateTime MeetDay => NominationTestApi.Today.AddDays(StartsInDays).ToDateTime(TimeOnly.MinValue);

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
        _visitor.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ChangeTimes_SuggestsTheLaterGroupsStartAndThePartsWeighIn_WhenTheFirstGroupGetsAStart()
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();
        MeetPreparation before = await ReadPreparationAsync(meet);

        // Act
        HttpResponseMessage response = await ChangeTimesAsync(meet, before.Groups[0].GroupId, new GroupTimes(At(11, 0), null, null));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation after = await ReadPreparationAsync(meet);

        // One lifter takes 10 minutes a lift, so the second group starts at 11:10 and the third lift ends 12:20.
        after.Groups[1].Times.StartsAt.ShouldBe(At(11, 10));
        after.Groups.ShouldAllBe(g => g.Times.WeighInFrom == At(9, 0) && g.Times.WeighInTo == At(10, 30));
        after.ExpectedEnd.ShouldBe(At(12, 20));
    }

    [Fact]
    public async Task ChangeTimes_MovesThePartsOtherTimes_WhenTheFirstStartChanges()
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();
        int first = (await ReadPreparationAsync(meet)).Groups[0].GroupId;
        (await ChangeTimesAsync(meet, first, new GroupTimes(At(11, 0), null, null))).EnsureSuccessStatusCode();
        GroupTimes suggested = (await ReadPreparationAsync(meet)).Groups[0].Times;

        // Act
        HttpResponseMessage response = await ChangeTimesAsync(meet, first, suggested with { StartsAt = At(12, 0) });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation after = await ReadPreparationAsync(meet);
        after.Groups[1].Times.StartsAt.ShouldBe(At(12, 10));
        after.Groups[0].Times.WeighInFrom.ShouldBe(At(10, 0));
        after.Groups[1].Times.WeighInTo.ShouldBe(At(11, 30));
    }

    [Fact]
    public async Task ChangeTimes_ChangesOnlyItself_WhenALaterGroupsStartChanges()
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();
        MeetPreparation before = await ReadPreparationAsync(meet);
        (await ChangeTimesAsync(meet, before.Groups[0].GroupId, new GroupTimes(At(11, 0), null, null))).EnsureSuccessStatusCode();
        GroupTimes second = (await ReadPreparationAsync(meet)).Groups[1].Times;

        // Act
        HttpResponseMessage response = await ChangeTimesAsync(meet, before.Groups[1].GroupId, second with { StartsAt = At(13, 0) });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation after = await ReadPreparationAsync(meet);
        after.Groups[0].Times.StartsAt.ShouldBe(At(11, 0));
        after.Groups[1].Times.ShouldBe(second with { StartsAt = At(13, 0) });
    }

    [Fact]
    public async Task ChangeTimes_SuggestsTheSecondPartsStartAndWeighIn_WhenTheFirstPartGetsAStart()
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/day-split", new SplitDayCommand(true), CancellationToken.None)).EnsureSuccessStatusCode();
        int first = (await ReadPreparationAsync(meet)).Groups[0].GroupId;

        // Act
        HttpResponseMessage response = await ChangeTimesAsync(meet, first, new GroupTimes(At(11, 0), null, null));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation after = await ReadPreparationAsync(meet);

        // A group alone in its part lifts 10 minutes a lift with 20-minute breaks, so the first part ends 12:10.
        after.Groups[1].Times.ShouldBe(new GroupTimes(At(12, 40), At(10, 40), At(12, 10)));
        after.Groups[0].Times.WeighInFrom.ShouldBe(At(9, 0));
        after.ExpectedEnd.ShouldBe(At(13, 50));
    }

    [Fact]
    public async Task SplitDay_SuggestsTheSecondPartsTimes_WhenTheGroupsAlreadyHaveTimes()
    {
        // Arrange
        string meet = await TimedMeetAsync();

        // Act
        HttpResponseMessage response = await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/day-split", new SplitDayCommand(true), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation after = await ReadPreparationAsync(meet);
        after.Groups[1].Times.ShouldBe(new GroupTimes(At(12, 40), At(10, 40), At(12, 10)));
    }

    [Fact]
    public async Task ChangeTimes_GivesEveryGroupOfThePartTheWeighInBeforeItsEarliestStart_AcrossPlatforms()
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();
        MeetPreparation before = await ReadPreparationAsync(meet);
        HttpResponseMessage platform = await _operator.PostAsync($"/meets/{meet}/preparation/platforms", null, CancellationToken.None);
        platform.EnsureSuccessStatusCode();
        int secondPlatform = await platform.Content.ReadFromJsonAsync<int>(CancellationToken.None);
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/groups/{before.Groups[1].GroupId}", new ChangeGroupCommand(secondPlatform, DayPart.First), CancellationToken.None))
            .EnsureSuccessStatusCode();
        (await ChangeTimesAsync(meet, before.Groups[0].GroupId, new GroupTimes(At(11, 0), null, null))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await ChangeTimesAsync(meet, before.Groups[1].GroupId, new GroupTimes(At(10, 30), At(9, 0), At(10, 30)));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation after = await ReadPreparationAsync(meet);
        after.Groups.Select(g => g.Times.StartsAt).ShouldBe([At(11, 0), At(10, 30)]);
        after.Groups.ShouldAllBe(g => g.Times.WeighInFrom == At(8, 30) && g.Times.WeighInTo == At(10, 0));
    }

    [Fact]
    public async Task ChangeTimes_ReturnsBadRequest_WhenTheWeighInEndsBeforeItStarts()
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();
        int first = (await ReadPreparationAsync(meet)).Groups[0].GroupId;

        // Act
        HttpResponseMessage response = await ChangeTimesAsync(meet, first, new GroupTimes(At(11, 0), At(10, 0), At(9, 0)));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Publish_ReturnsConflict_WhileAGroupWithLiftersLacksATime()
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/schedule/publish", null, CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.GroupWithoutTime");
    }

    [Fact]
    public async Task Publish_PublishesTheSchedule_WhenEveryGroupHasAStartAndAWeighIn()
    {
        // Arrange
        string meet = await MeetWithTwoGroupsAsync();
        MeetPreparation before = await ReadPreparationAsync(meet);
        (await ChangeTimesAsync(meet, before.Groups[0].GroupId, new GroupTimes(At(11, 0), At(9, 0), At(10, 30)))).EnsureSuccessStatusCode();
        (await ChangeTimesAsync(meet, before.Groups[1].GroupId, new GroupTimes(At(11, 30), At(9, 0), At(10, 30)))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/schedule/publish", null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadScheduleAsync(_visitor, meet)).PublishedAt.ShouldNotBeNull();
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
        schedule.Groups.Count.ShouldBe(2);
    }

    [Fact]
    public async Task GetSchedule_ShowsEachGroupsTimesAndLifters_ToAVisitorOncePublished()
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
        schedule.Groups.Select(g => g.Times.StartsAt).ShouldBe([At(11, 0), At(11, 10)]);
        schedule.Groups.ShouldAllBe(g => g.Lifters.Count == 1);
        schedule.Groups[0].Description.ShouldNotBeEmpty();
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
    public async Task ChangeTimes_MovesTheLastUpdatedStamp_OfAPublishedSchedule()
    {
        // Arrange
        string meet = await TimedMeetAsync();
        (await _operator.PostAsync($"/meets/{meet}/preparation/schedule/publish", null, CancellationToken.None)).EnsureSuccessStatusCode();
        MeetPreparation published = await ReadPreparationAsync(meet);

        // Act
        await ChangeTimesAsync(meet, published.Groups[1].GroupId, published.Groups[1].Times with { StartsAt = At(13, 0) });

        // Assert
        MeetSchedule schedule = await ReadScheduleAsync(_visitor, meet);
        schedule.UpdatedAt.ShouldNotBeNull();
        schedule.UpdatedAt.Value.ShouldBeGreaterThan(published.ScheduleUpdatedAt!.Value);
        schedule.Groups[1].Times.StartsAt.ShouldBe(At(13, 0));
    }

    [Fact]
    public async Task UpdateMeet_MovesTheTimes_ByTheDaysTheStartDateMoves()
    {
        // Arrange
        string meet = await TimedMeetAsync();

        // Act
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: StartsInDays + 2);

        // Assert
        MeetPreparation after = await ReadPreparationAsync(meet);
        after.Groups[0].Times.StartsAt.ShouldBe(At(11, 0).AddDays(2));
        after.Groups[1].Times.WeighInFrom.ShouldBe(At(9, 0).AddDays(2));
    }

    private static DateTime At(int hour, int minute) => MeetDay.AddHours(hour).AddMinutes(minute);

    private static async Task ShouldBeConflictAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync(CancellationToken.None)).ShouldContain(code);
    }

    private static async Task<MeetSchedule> ReadScheduleAsync(HttpClient client, string meet)
    {
        HttpResponseMessage response = await client.GetAsync($"/meets/{meet}/schedule", CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MeetSchedule>(CancellationToken.None))!;
    }

    private async Task<MeetPreparation> ReadPreparationAsync(string meet)
    {
        HttpResponseMessage response = await _operator.GetAsync($"/meets/{meet}/preparation", CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MeetPreparation>(CancellationToken.None))!;
    }

    private Task<HttpResponseMessage> ChangeTimesAsync(string meet, int groupId, GroupTimes times) =>
        _operator.PutAsJsonAsync(
            $"/meets/{meet}/preparation/groups/{groupId}/times",
            new ChangeGroupTimesCommand(times.StartsAt, times.WeighInFrom, times.WeighInTo),
            CancellationToken.None);

    private async Task<string> TimedMeetAsync()
    {
        string meet = await MeetWithTwoGroupsAsync();
        int first = (await ReadPreparationAsync(meet)).Groups[0].GroupId;
        (await ChangeTimesAsync(meet, first, new GroupTimes(At(11, 0), null, null))).EnsureSuccessStatusCode();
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

        HttpResponseMessage added = await _operator.PostAsJsonAsync($"/meets/{meet}/preparation/groups", new AddGroupCommand(proposed.Platforms[0].PlatformId), CancellationToken.None);
        added.EnsureSuccessStatusCode();
        int secondGroup = await added.Content.ReadFromJsonAsync<int>(CancellationToken.None);

        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifters[1]], secondGroup), CancellationToken.None))
            .EnsureSuccessStatusCode();

        return meet;
    }
}
