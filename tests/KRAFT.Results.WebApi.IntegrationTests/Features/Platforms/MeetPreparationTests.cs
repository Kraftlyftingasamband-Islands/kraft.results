using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

[Collection(nameof(NominationsCollection))]
public sealed class MeetPreparationTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _operator = fixture.Factory!.CreateClient();

    private static DateOnly MeetDay => NominationTestApi.Today.AddDays(10);

    public async ValueTask InitializeAsync() => await PreparationTestApi.SignInAsOperatorAsync(_operator);

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _operator.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task DrawLots_GivesEveryRegisteredLifterADifferentNumberFromOneToTheirCount()
    {
        // Arrange
        (string meet, _) = await ClosedMeetWithLiftersAsync(3);

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation preparation = await ReadAsync(_operator, meet);
        preparation.Unplaced.Select(l => l.LotNo).ShouldBe([1, 2, 3], ignoreOrder: true);
        preparation.HasDrawnLots.ShouldBeTrue();
    }

    [Fact]
    public async Task DrawLots_ReturnsConflict_WhileRegistrationIsOpen()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.RegistrationOpen");
        MeetPreparation preparation = await ReadAsync(_operator, meet);
        preparation.IsRegistrationOpen.ShouldBeTrue();
        preparation.RegistrationClosesOn.ShouldBe(NominationTestApi.Today.AddDays(30 - RegistrationDeadlines.RegistrationClosesDaysBefore));
    }

    [Fact]
    public async Task ProposeGroups_ReturnsConflict_WhileRegistrationIsOpen()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.RegistrationOpen");
    }

    [Fact]
    public async Task DrawLots_ReturnsConflict_OnceALifterIsWeighedIn()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(2);
        (await NominationTestApi.WeighInAsync(_admin, meet, lifters[0].Slug, lifters[0].Limit - 1m)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.LotsLocked");
    }

    [Fact]
    public async Task CreateNomination_GivesTheHighestNumberPlusOne_AfterTheDraw()
    {
        // Arrange
        (string meet, _) = await ClosedMeetWithLiftersAsync(2);
        (await _operator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None)).EnsureSuccessStatusCode();
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string late = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        await NominationTestApi.RegisterInClassAsync(_admin, meet, late);

        // Assert
        MeetPreparation preparation = await ReadAsync(_operator, meet);
        preparation.Unplaced.Single(l => l.AthleteSlug == late).LotNo.ShouldBe(3);
    }

    [Fact]
    public async Task CreateNomination_GivesNoNumber_BeforeTheDraw()
    {
        // Arrange
        (string meet, _) = await ClosedMeetWithLiftersAsync(1);
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string late = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        await NominationTestApi.RegisterInClassAsync(_admin, meet, late);

        // Assert
        MeetPreparation preparation = await ReadAsync(_operator, meet);
        preparation.Unplaced.Single(l => l.AthleteSlug == late).LotNo.ShouldBeNull();
    }

    [Fact]
    public async Task CorrectLotNumber_ReturnsConflict_WhenAnotherLifterHoldsTheNumber()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(2);
        (await _operator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None)).EnsureSuccessStatusCode();
        MeetPreparation drawn = await ReadAsync(_operator, meet);
        int othersNumber = drawn.Unplaced.Single(l => l.AthleteSlug == lifters[1].Slug).LotNo!.Value;

        // Act
        HttpResponseMessage response = await CorrectLotAsync(meet, lifters[0].Slug, othersNumber);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.LotNumberTaken");
    }

    [Fact]
    public async Task CorrectLotNumber_StoresAFreeNumber()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(2);
        (await _operator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await CorrectLotAsync(meet, lifters[0].Slug, 17);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation preparation = await ReadAsync(_operator, meet);
        preparation.Unplaced.Single(l => l.AthleteSlug == lifters[0].Slug).LotNo.ShouldBe(17);
    }

    [Fact]
    public async Task CorrectLotNumber_ReturnsBadRequest_ForZero()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);

        // Act
        HttpResponseMessage response = await CorrectLotAsync(meet, lifters[0].Slug, 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ProposeGroups_PlacesEveryLifterInAGroupOnPlatformOne()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(3);

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation preparation = await ReadAsync(_operator, meet);
        preparation.Platforms.ShouldHaveSingleItem().Number.ShouldBe(1);
        PreparationSession session = preparation.Sessions.ShouldHaveSingleItem();
        session.Number.ShouldBe(1);
        session.Day.ShouldBe(preparation.Days[0]);
        PreparationGroup group = session.Groups.ShouldHaveSingleItem();
        group.Number.ShouldBe(1);
        group.Lifters.Select(l => l.AthleteSlug).ShouldBe(lifters.Select(l => l.Slug), ignoreOrder: true);
        preparation.Unplaced.ShouldBeEmpty();
    }

    [Fact]
    public async Task ChangeNomination_TakesTheLifterOutOfTheGroup_WhenTheClassChanges()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (int nominationId, _) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10);
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();
        int otherClass = (await NominationTestApi.ReadAllAsync(_admin, meet)).Registered.Single()
            .Options.Single(o => o.Slug == "open").WeightCategories[1].WeightCategoryId;

        // Act
        (await NominationTestApi.PutAsync(_admin, meet, nominationId, "open", otherClass)).EnsureSuccessStatusCode();

        // Assert
        MeetPreparation preparation = await ReadAsync(_operator, meet);
        preparation.Unplaced.ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifter);
    }

    [Fact]
    public async Task WithdrawNomination_TakesTheLifterOutOfTheGroup()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (int nominationId, _) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10);
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        (await NominationTestApi.RemoveAsync(_admin, meet, nominationId, "Meiddist")).EnsureSuccessStatusCode();

        // Assert
        MeetPreparation preparation = await ReadAsync(_operator, meet);
        preparation.Sessions.ShouldHaveSingleItem().Groups.ShouldHaveSingleItem().Lifters.ShouldBeEmpty();
        preparation.Unplaced.ShouldBeEmpty();
    }

    [Fact]
    public async Task AddParticipant_KeepsTheRegistrationsLotNumberAndGroup()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(2);
        (await _operator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None)).EnsureSuccessStatusCode();
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();
        int lotNo = (await ReadAsync(_operator, meet)).Sessions[0].Groups[0].Lifters.Single(l => l.AthleteSlug == lifters[0].Slug).LotNo!.Value;

        // Act
        (await NominationTestApi.WeighInAsync(_admin, meet, lifters[0].Slug, lifters[0].Limit - 1m)).EnsureSuccessStatusCode();

        // Assert
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        Participation participation = await dbContext.Set<Participation>()
            .AsNoTracking()
            .SingleAsync(p => p.MeetId == meetId, CancellationToken.None);
        participation.LotNo.ShouldBe(lotNo);
        participation.LiftingGroupId.ShouldBe((await ReadAsync(_operator, meet)).Sessions[0].Groups[0].GroupId);
    }

    [Fact]
    public async Task MoveLifters_MovesALifterToAnotherGroupAndBack()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(2);
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();
        MeetPreparation proposed = await ReadAsync(_operator, meet);
        int newGroup = await AddGroupAsync(meet, proposed.Platforms[0].PlatformId);

        // Act
        HttpResponseMessage response = await _operator.PutAsJsonAsync(
            $"/meets/{meet}/preparation/lifters/group",
            new MoveLiftersCommand([lifters[0].Slug], newGroup),
            CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation moved = await ReadAsync(_operator, meet);
        PreparationTestApi.GroupsOf(moved).Single(g => g.GroupId == newGroup).Lifters.ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifters[0].Slug);
        PreparationTestApi.GroupsOf(moved).Single(g => g.GroupId == newGroup).Number.ShouldBe(2);
    }

    [Fact]
    public async Task RemoveGroup_ReturnsConflict_WhenTheGroupHasLifters()
    {
        // Arrange
        (string meet, _) = await ClosedMeetWithLiftersAsync(1);
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();
        int groupId = (await ReadAsync(_operator, meet)).Sessions[0].Groups[0].GroupId;

        // Act
        HttpResponseMessage response = await _operator.DeleteAsync($"/meets/{meet}/preparation/groups/{groupId}", CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.GroupNotEmpty");
    }

    [Fact]
    public async Task RemoveGroup_RemovesAnEmptyGroupAndNumbersTheRestAgain()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null);
        int platformId = await AddPlatformAsync(meet);
        int first = await AddGroupAsync(meet, platformId);
        int second = await AddGroupAsync(meet, platformId);

        // Act
        HttpResponseMessage response = await _operator.DeleteAsync($"/meets/{meet}/preparation/groups/{first}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        PreparationGroup remaining = (await ReadAsync(_operator, meet)).Sessions.ShouldHaveSingleItem().Groups.ShouldHaveSingleItem();
        remaining.GroupId.ShouldBe(second);
        remaining.Number.ShouldBe(1);
    }

    [Fact]
    public async Task RemovePlatform_ReturnsConflict_WhenThePlatformHasGroups()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null);
        int platformId = await AddPlatformAsync(meet);
        await AddGroupAsync(meet, platformId);

        // Act
        HttpResponseMessage response = await _operator.DeleteAsync($"/meets/{meet}/preparation/platforms/{platformId}", CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.PlatformNotEmpty");
    }

    [Fact]
    public async Task ProposeGroups_PutsTheGroupsInSessionsTwoAtATime()
    {
        // Arrange: a class of up to 14 lifters is one group, and each lifter more than a whole number of groups adds one.
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10);
        List<string> sizes = [];
        int registered = 0;

        // Act
        foreach (int lifters in (int[])[1, 15, 29, 43, 57])
        {
            for (; registered < lifters; registered++)
            {
                string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, withKennitala: false);
                await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
            }

            await ProposeAsync(meet);
            MeetPreparation preparation = await ReadAsync(_operator, meet);
            sizes.Add(string.Join('+', PreparationTestApi.Layout(preparation).Select(s => s.Count)));
            preparation.Sessions.ShouldAllBe(s => s.Day == preparation.Days[0]);
        }

        // Assert
        sizes.ShouldBe(["1", "2", "2+1", "2+2", "2+2+1"]);
    }

    [Fact]
    public async Task ProposeGroups_ReplacesTheSessionsAndTheirTypedTimes()
    {
        // Arrange
        (string meet, _) = await ClosedMeetWithLiftersAsync(1);
        int platformId = await AddPlatformAsync(meet);
        await PreparationTestApi.AddGroupsAsync(_operator, meet, platformId, 3);
        MeetPreparation before = await ReadAsync(_operator, meet);
        (await PreparationTestApi.ChangeSessionAsync(_operator, meet, before.Sessions[0].SessionId, before.Days[0], new TimeOnly(9, 0))).EnsureSuccessStatusCode();

        // Act
        await ProposeAsync(meet);

        // Assert
        PreparationSession session = (await ReadAsync(_operator, meet)).Sessions.ShouldHaveSingleItem();
        session.Groups.ShouldHaveSingleItem().Lifters.Count.ShouldBe(1);
        session.WeighInFrom.ShouldBeNull();
    }

    [Fact]
    public async Task AddGroup_FillsTheLastSessionWithTwoGroups_ThenMakesANewOneOnTheSameDay()
    {
        // Arrange
        (string meet, int platformId, List<int> groups) = await MeetWithGroupsAsync(0);
        await PreparationTestApi.MoveMeetAsync(_admin, meet, MeetDay, MeetDay.AddDays(1));
        groups.Add(await AddGroupAsync(meet, platformId));
        MeetPreparation first = await ReadAsync(_operator, meet);
        first.Sessions.ShouldHaveSingleItem().Day.ShouldBe(MeetDay);
        (await PreparationTestApi.ChangeSessionAsync(_operator, meet, first.Sessions[0].SessionId, MeetDay.AddDays(1), null)).EnsureSuccessStatusCode();

        // Act
        groups.Add(await AddGroupAsync(meet, platformId));
        groups.Add(await AddGroupAsync(meet, platformId));

        // Assert
        MeetPreparation after = await ReadAsync(_operator, meet);
        PreparationTestApi.ShouldBeLayout(after, [groups[0], groups[1]], [groups[2]]);
        after.Sessions.Select(s => s.Day).ShouldBe([MeetDay.AddDays(1), MeetDay.AddDays(1)]);
    }

    [Fact]
    public async Task AddGroup_CountsOnlyTheGroupsOnItsPlatform()
    {
        // Arrange
        (string meet, _, List<int> groups) = await MeetWithGroupsAsync(2);
        int secondPlatform = await AddPlatformAsync(meet);

        // Act
        int added = await AddGroupAsync(meet, secondPlatform);

        // Assert
        PreparationTestApi.ShouldBeLayout(await ReadAsync(_operator, meet), [groups[0], groups[1], added]);
    }

    [Fact]
    public async Task ChangeGroup_PutsTheGroupLastInASessionWithRoom_AndNumbersTheGroupsAgain()
    {
        // Arrange
        (string meet, int platformId, List<int> groups) = await MeetWithGroupsAsync(4);
        MeetPreparation before = await ReadAsync(_operator, meet);

        // Act
        HttpResponseMessage response = await PreparationTestApi.ChangeGroupAsync(_operator, meet, groups[0], platformId, before.Sessions[1].SessionId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        PreparationTestApi.ShouldBeLayout(await ReadAsync(_operator, meet), [groups[1]], [groups[2], groups[3], groups[0]]);
    }

    [Fact]
    public async Task ChangeGroup_ReturnsConflict_WhenTheSessionHasThreeGroupsOnThePlatform()
    {
        // Arrange
        (string meet, int platformId, List<int> groups) = await MeetWithGroupsAsync(4);
        MeetPreparation before = await ReadAsync(_operator, meet);
        int full = before.Sessions[0].SessionId;
        (await PreparationTestApi.ChangeGroupAsync(_operator, meet, groups[2], platformId, full)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await PreparationTestApi.ChangeGroupAsync(_operator, meet, groups[3], platformId, full);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.SessionFull");
        PreparationTestApi.ShouldBeLayout(await ReadAsync(_operator, meet), [groups[0], groups[1], groups[2]], [groups[3]]);
    }

    [Fact]
    public async Task ChangeGroup_MakesANewSessionDirectlyAfterTheGroupsOwn_WithoutASessionId()
    {
        // Arrange
        (string meet, int platformId, List<int> groups) = await MeetWithGroupsAsync(4);

        // Act
        HttpResponseMessage response = await PreparationTestApi.ChangeGroupAsync(_operator, meet, groups[0], platformId, sessionId: null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation after = await ReadAsync(_operator, meet);
        PreparationTestApi.ShouldBeLayout(after, [groups[1]], [groups[0]], [groups[2], groups[3]]);
        after.Sessions.ShouldAllBe(s => s.Day == after.Days[0]);
    }

    [Fact]
    public async Task ChangeGroup_DeletesTheSessionTheGroupLeavesEmpty_AndNumbersTheRestAgain()
    {
        // Arrange
        (string meet, int platformId, List<int> groups) = await MeetWithGroupsAsync(3);
        (await PreparationTestApi.ChangeGroupAsync(_operator, meet, groups[1], platformId, sessionId: null)).EnsureSuccessStatusCode();
        MeetPreparation before = await ReadAsync(_operator, meet);

        // Act
        HttpResponseMessage response = await PreparationTestApi.ChangeGroupAsync(_operator, meet, groups[0], platformId, before.Sessions[2].SessionId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation after = await ReadAsync(_operator, meet);
        PreparationTestApi.ShouldBeLayout(after, [groups[1]], [groups[2], groups[0]]);
        after.Sessions.Select(s => s.SessionId).ShouldBe([before.Sessions[1].SessionId, before.Sessions[2].SessionId]);
    }

    [Fact]
    public async Task ChangeGroup_KeepsTheSession_WhenOnlyThePlatformChanges()
    {
        // Arrange
        (string meet, _, List<int> groups) = await MeetWithGroupsAsync(2);
        int secondPlatform = await AddPlatformAsync(meet);
        int sessionId = (await ReadAsync(_operator, meet)).Sessions[0].SessionId;

        // Act
        HttpResponseMessage response = await PreparationTestApi.ChangeGroupAsync(_operator, meet, groups[0], secondPlatform, sessionId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetPreparation after = await ReadAsync(_operator, meet);
        PreparationTestApi.ShouldBeLayout(after, [groups[1], groups[0]]);
        after.Sessions[0].Groups[1].PlatformNumber.ShouldBe(2);
    }

    [Fact]
    public async Task ChangeGroup_ReturnsConflict_WhenTheNewPlatformIsFullInTheSession()
    {
        // Arrange
        (string meet, int firstPlatform, List<int> groups) = await MeetWithGroupsAsync(3);
        int sessionId = (await ReadAsync(_operator, meet)).Sessions[0].SessionId;
        (await PreparationTestApi.ChangeGroupAsync(_operator, meet, groups[2], firstPlatform, sessionId)).EnsureSuccessStatusCode();
        int secondPlatform = await AddPlatformAsync(meet);
        int other = await AddGroupAsync(meet, secondPlatform);

        // Act
        HttpResponseMessage response = await PreparationTestApi.ChangeGroupAsync(_operator, meet, other, firstPlatform, sessionId);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.SessionFull");
    }

    [Fact]
    public async Task ChangeGroup_ChangesNothing_WhenPlatformAndSessionAreTheSame()
    {
        // Arrange
        (string meet, int platformId, List<int> groups) = await MeetWithGroupsAsync(2);
        int sessionId = (await ReadAsync(_operator, meet)).Sessions[0].SessionId;

        // Act
        HttpResponseMessage response = await PreparationTestApi.ChangeGroupAsync(_operator, meet, groups[0], platformId, sessionId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        PreparationTestApi.ShouldBeLayout(await ReadAsync(_operator, meet), [groups[0], groups[1]]);
    }

    [Fact]
    public async Task ChangeGroup_ReturnsNotFound_ForASessionOfAnotherMeet()
    {
        // Arrange
        (string meet, int platformId, List<int> groups) = await MeetWithGroupsAsync(1);
        (string otherMeet, _, _) = await MeetWithGroupsAsync(1);
        int otherSession = (await ReadAsync(_operator, otherMeet)).Sessions[0].SessionId;

        // Act
        HttpResponseMessage response = await PreparationTestApi.ChangeGroupAsync(_operator, meet, groups[0], platformId, otherSession);

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.NotFound, "Preparation.SessionNotFound");
    }

    [Fact]
    public async Task RemoveGroup_DeletesTheSessionItLeavesEmpty()
    {
        // Arrange
        (string meet, int platformId, List<int> groups) = await MeetWithGroupsAsync(2);
        (await PreparationTestApi.ChangeGroupAsync(_operator, meet, groups[1], platformId, sessionId: null)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _operator.DeleteAsync($"/meets/{meet}/preparation/groups/{groups[0]}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        PreparationTestApi.ShouldBeLayout(await ReadAsync(_operator, meet), [groups[1]]);
    }

    [Theory]
    [InlineData("day-split")]
    [InlineData("groups/1/times")]
    public async Task TheEndpointsSessionsReplaced_AreGone(string path)
    {
        // Arrange
        (string meet, _, _) = await MeetWithGroupsAsync(1);

        // Act
        HttpResponseMessage response = await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/{path}", new { }, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteMeet_DeletesItsPlatformsGroupsAndSessions()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null);
        int platformId = await AddPlatformAsync(meet);
        await AddGroupAsync(meet, platformId);
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);

        // Act
        HttpResponseMessage response = await _admin.DeleteAsync($"/meets/{meet}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        (await dbContext.Set<Platform>().AnyAsync(p => p.PlatformId == platformId, CancellationToken.None)).ShouldBeFalse();
        (await dbContext.Set<LiftingSession>().AnyAsync(s => s.MeetId == meetId, CancellationToken.None)).ShouldBeFalse();
    }

    [Fact]
    public async Task GetPreparation_ReturnsConflict_ForAnInternationalMeet()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null, isInternational: true);

        // Act
        HttpResponseMessage response = await _admin.GetAsync($"/meets/{meet}/preparation", CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.InternationalMeet");
    }

    [Fact]
    public async Task DrawLots_ReturnsConflict_ForAnInternationalMeet()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null, isInternational: true);

        // Act
        HttpResponseMessage response = await _admin.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response, "Preparation.InternationalMeet");
    }

    [Fact]
    public async Task GetPreparation_ReturnsMeetEnded_ForMeetOperatorAfterLastDay()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: -1, opensInDays: null);

        // Act
        HttpResponseMessage response = await _operator.GetAsync($"/meets/{meet}/preparation", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetPreparation_ListsParticipationsWithoutRegistration_InAMeetThatTakesNoRegistrations()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null);
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (await NominationTestApi.WeighInAsync(_admin, meet, lifter, 80m)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(_operator, meet)).Sessions.ShouldHaveSingleItem().Groups.ShouldHaveSingleItem().Lifters.ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifter);
    }

    private static Task<MeetPreparation> ReadAsync(HttpClient client, string meet) => PreparationTestApi.ReadAsync(client, meet);

    private static Task ShouldBeConflictAsync(HttpResponseMessage response, string code) =>
        PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, code);

    private Task<HttpResponseMessage> CorrectLotAsync(string meet, string athleteSlug, int lotNo) =>
        _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lots/{athleteSlug}", new CorrectLotNumberCommand(lotNo), CancellationToken.None);

    private Task<int> AddPlatformAsync(string meet) => PreparationTestApi.AddPlatformAsync(_operator, meet);

    private Task<int> AddGroupAsync(string meet, int platformId) => PreparationTestApi.AddGroupAsync(_operator, meet, platformId);

    private async Task ProposeAsync(string meet) =>
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();

    // A meet that takes no registrations, with one platform and the given number of empty groups, two to each session.
    private async Task<(string Meet, int PlatformId, List<int> Groups)> MeetWithGroupsAsync(int count)
    {
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null);
        int platformId = await AddPlatformAsync(meet);
        return (meet, platformId, await PreparationTestApi.AddGroupsAsync(_operator, meet, platformId, count));
    }

    // Lifters registered while registration was open; the meet is then moved so registration has closed.
    private async Task<(string Meet, List<(string Slug, decimal Limit)> Lifters)> ClosedMeetWithLiftersAsync(int count)
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        List<(string Slug, decimal Limit)> lifters = [];

        for (int i = 0; i < count; i++)
        {
            string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
            (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
            lifters.Add((lifter, limit));
        }

        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10);
        return (meet, lifters);
    }
}
