using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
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
        PreparationGroup group = preparation.Groups.ShouldHaveSingleItem();
        group.Number.ShouldBe(1);
        group.DayPart.ShouldBe(DayPart.First);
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
        preparation.Groups.ShouldHaveSingleItem().Lifters.ShouldBeEmpty();
        preparation.Unplaced.ShouldBeEmpty();
    }

    [Fact]
    public async Task AddParticipant_KeepsTheRegistrationsLotNumberAndGroup()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(2);
        (await _operator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None)).EnsureSuccessStatusCode();
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();
        int lotNo = (await ReadAsync(_operator, meet)).Groups[0].Lifters.Single(l => l.AthleteSlug == lifters[0].Slug).LotNo!.Value;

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
        participation.LiftingGroupId.ShouldBe((await ReadAsync(_operator, meet)).Groups[0].GroupId);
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
        moved.Groups.Single(g => g.GroupId == newGroup).Lifters.ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifters[0].Slug);
        moved.Groups.Single(g => g.GroupId == newGroup).Number.ShouldBe(2);
    }

    [Fact]
    public async Task RemoveGroup_ReturnsConflict_WhenTheGroupHasLifters()
    {
        // Arrange
        (string meet, _) = await ClosedMeetWithLiftersAsync(1);
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();
        int groupId = (await ReadAsync(_operator, meet)).Groups[0].GroupId;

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
        PreparationGroup remaining = (await ReadAsync(_operator, meet)).Groups.ShouldHaveSingleItem();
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
    public async Task SplitDay_PutsTheLaterHalfOfEachPlatformsGroupsInTheSecondPart()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null);
        int platformId = await AddPlatformAsync(meet);
        await AddGroupAsync(meet, platformId);
        await AddGroupAsync(meet, platformId);
        await AddGroupAsync(meet, platformId);

        // Act
        HttpResponseMessage response = await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/day-split", new SplitDayCommand(true), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(_operator, meet)).Groups.Select(g => g.DayPart).ShouldBe([DayPart.First, DayPart.First, DayPart.Second]);
    }

    [Fact]
    public async Task DeleteMeet_DeletesItsPlatformsAndGroups()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null);
        int platformId = await AddPlatformAsync(meet);
        await AddGroupAsync(meet, platformId);

        // Act
        HttpResponseMessage response = await _admin.DeleteAsync($"/meets/{meet}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        (await dbContext.Set<Platform>().AnyAsync(p => p.PlatformId == platformId, CancellationToken.None)).ShouldBeFalse();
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
        (await ReadAsync(_operator, meet)).Groups.ShouldHaveSingleItem().Lifters.ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifter);
    }

    private static async Task<MeetPreparation> ReadAsync(HttpClient client, string meet)
    {
        HttpResponseMessage response = await client.GetAsync($"/meets/{meet}/preparation", CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MeetPreparation>(CancellationToken.None))!;
    }

    private static async Task ShouldBeConflictAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync(CancellationToken.None)).ShouldContain(code);
    }

    private Task<HttpResponseMessage> CorrectLotAsync(string meet, string athleteSlug, int lotNo) =>
        _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lots/{athleteSlug}", new CorrectLotNumberCommand(lotNo), CancellationToken.None);

    private async Task<int> AddPlatformAsync(string meet)
    {
        HttpResponseMessage response = await _operator.PostAsync($"/meets/{meet}/preparation/platforms", null, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<int>(CancellationToken.None);
    }

    private async Task<int> AddGroupAsync(string meet, int platformId)
    {
        HttpResponseMessage response = await _operator.PostAsJsonAsync($"/meets/{meet}/preparation/groups", new AddGroupCommand(platformId), CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<int>(CancellationToken.None);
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
