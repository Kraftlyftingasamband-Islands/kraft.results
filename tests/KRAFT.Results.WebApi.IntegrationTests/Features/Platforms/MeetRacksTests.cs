using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

[Collection(nameof(NominationsCollection))]
public sealed class MeetRacksTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int BenchpressMeetTypeId = 2;
    private const int DeadliftMeetTypeId = 3;

    private static readonly RackSettings FullSettings = new(8, SquatRackPosition.LeftIn, "Lyftir með belti", 5, 2, 10, "Fætur á kubbum", BenchLiftOff: false);
    private static readonly RackSettings OtherSettings = new(9, SquatRackPosition.In, "Annað", 6, 3, 11, "Engir kubbar", BenchLiftOff: true);

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _operator = fixture.Factory!.CreateClient();
    private readonly HttpClient _anonymous = fixture.Factory!.CreateClient();

    public async ValueTask InitializeAsync() => await PreparationTestApi.SignInAsOperatorAsync(_operator);

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _operator.Dispose();
        _anonymous.Dispose();
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(RackSetting.SquatRackHeight)]
    [InlineData(RackSetting.SquatRackPosition)]
    [InlineData(RackSetting.SquatNote)]
    [InlineData(RackSetting.BenchRackHeight)]
    [InlineData(RackSetting.BenchSafetyHeight)]
    [InlineData(RackSetting.BenchBlocksCm)]
    [InlineData(RackSetting.BenchNote)]
    [InlineData(RackSetting.BenchLiftOff)]
    public async Task Change_ChangesTheNamedSetting_AndLeavesTheOthers(RackSetting setting)
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifter, FullSettings);

        // Act
        HttpResponseMessage response = await RackTestApi.ChangeAsync(_operator, meet, lifter, setting, OtherSettings);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        RackSettings expected = setting switch
        {
            RackSetting.SquatRackHeight => FullSettings with { SquatRackHeight = 9 },
            RackSetting.SquatRackPosition => FullSettings with { SquatRackPosition = SquatRackPosition.In },
            RackSetting.SquatNote => FullSettings with { SquatNote = "Annað" },
            RackSetting.BenchRackHeight => FullSettings with { BenchRackHeight = 6 },
            RackSetting.BenchSafetyHeight => FullSettings with { BenchSafetyHeight = 3 },
            RackSetting.BenchBlocksCm => FullSettings with { BenchBlocksCm = 11 },
            RackSetting.BenchNote => FullSettings with { BenchNote = "Engir kubbar" },
            _ => FullSettings with { BenchLiftOff = true },
        };
        (await SettingsAsync(meet, lifter)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(RackSetting.SquatRackHeight)]
    [InlineData(RackSetting.SquatNote)]
    [InlineData(RackSetting.BenchSafetyHeight)]
    public async Task Change_ClearsASettingGivenAsNull(RackSetting setting)
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifter, FullSettings);

        // Act
        (await RackTestApi.ChangeAsync(_operator, meet, lifter, setting, RackSettings.None)).EnsureSuccessStatusCode();

        // Assert
        RackSettings expected = setting switch
        {
            RackSetting.SquatRackHeight => FullSettings with { SquatRackHeight = null },
            RackSetting.SquatNote => FullSettings with { SquatNote = null },
            _ => FullSettings with { BenchSafetyHeight = null },
        };
        (await SettingsAsync(meet, lifter)).ShouldBe(expected);
    }

    [Fact]
    public async Task Change_StoresABlankNoteAsNone()
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifter, FullSettings);

        // Act
        (await RackTestApi.ChangeAsync(_operator, meet, lifter, RackSetting.BenchNote, RackSettings.None with { BenchNote = "   " })).EnsureSuccessStatusCode();

        // Assert
        (await SettingsAsync(meet, lifter)).BenchNote.ShouldBeNull();
    }

    [Fact]
    public async Task Change_IgnoresABadValueOfASettingItDoesNotName()
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();

        // Act
        HttpResponseMessage response = await RackTestApi.ChangeAsync(_operator, meet, lifter, RackSetting.BenchRackHeight, RackSettings.None with { BenchRackHeight = 4, SquatRackHeight = 100 });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SettingsAsync(meet, lifter)).ShouldBe(RackSettings.None with { BenchRackHeight = 4 });
    }

    [Fact]
    public async Task WeighInPage_GivesTheParticipation_TheSettingsOfALifterNotYetWeighedIn()
    {
        // Arrange
        (string meet, string lifter, decimal limit) = await ClosedMeetWithLifterAsync();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifter, FullSettings);
        RackLifter before = await RackTestApi.ReadLifterAsync(_operator, meet, lifter);

        // Act
        (await WeighInAsync(_operator, meet, lifter, limit - 1m)).EnsureSuccessStatusCode();

        // Assert
        before.IsWeighedIn.ShouldBeFalse();
        RackLifter after = await RackTestApi.ReadLifterAsync(_operator, meet, lifter);
        after.IsWeighedIn.ShouldBeTrue();
        after.Settings.ShouldBe(FullSettings);
    }

    [Fact]
    public async Task ResultsPage_GivesTheParticipation_TheSettingsOfALifterNotYetWeighedIn()
    {
        // Arrange
        (string meet, string lifter, decimal limit) = await ClosedMeetWithLifterAsync();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifter, FullSettings);

        // Act
        (await NominationTestApi.WeighInAsync(_admin, meet, lifter, limit - 1m)).EnsureSuccessStatusCode();

        // Assert
        RackLifter after = await RackTestApi.ReadLifterAsync(_operator, meet, lifter);
        after.IsWeighedIn.ShouldBeTrue();
        after.Settings.ShouldBe(FullSettings);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WeighIn_GivesTheSettingsSavedOnTheRegistration_WhileTheLifterIsBeingWeighedIn(bool onWeighInPage)
    {
        // Arrange
        (string meet, string lifter, decimal limit) = await ClosedMeetWithLifterAsync();
        LifterRackSettings settings = LifterRackSettings.Create(FullSettings, [Discipline.Squat, Discipline.Bench]).FromResult();

        // Act
        HttpResponseMessage response = await RegistrationRace.SendWhileRegistrationChangesAsync(
            fixture,
            _admin,
            meet,
            () => onWeighInPage ? WeighInAsync(_operator, meet, lifter, limit - 1m) : NominationTestApi.WeighInAsync(_admin, meet, lifter, limit - 1m),
            (registration, _) => registration.ChangeRackSettings(settings));

        // Assert
        response.IsSuccessStatusCode.ShouldBeTrue();
        RackLifter weighed = await RackTestApi.ReadLifterAsync(_operator, meet, lifter);
        weighed.IsWeighedIn.ShouldBeTrue();
        weighed.Settings.ShouldBe(FullSettings);
    }

    [Fact]
    public async Task Change_KeepsASettingSavedOnTheRegistration_WhileItWaitedForIt()
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();
        LifterRackSettings saved = LifterRackSettings.Create(RackSettings.None with { SquatRackHeight = 8 }, [Discipline.Squat]).FromResult();

        // Act
        HttpResponseMessage response = await RegistrationRace.SendWhileRegistrationChangesAsync(
            fixture,
            _admin,
            meet,
            () => RackTestApi.ChangeAsync(_operator, meet, lifter, RackSetting.BenchRackHeight, FullSettings),
            (registration, _) => registration.ChangeRackSettings(saved));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SettingsAsync(meet, lifter)).ShouldBe(RackSettings.None with { SquatRackHeight = 8, BenchRackHeight = 5 });
    }

    [Fact]
    public async Task WeighIn_LeavesTheSettingsOfBothRows_WhenAWeighedLifterIsCorrected()
    {
        // Arrange
        (string meet, string lifter, decimal limit) = await ClosedMeetWithLifterAsync();
        (await WeighInAsync(_operator, meet, lifter, limit - 1m)).EnsureSuccessStatusCode();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifter, FullSettings);

        // Act
        (await WeighInAsync(_operator, meet, lifter, limit - 2m)).EnsureSuccessStatusCode();
        RackSettings onParticipation = await SettingsAsync(meet, lifter);
        RackSettings onRegistration = await RegistrationSettingsAsync(meet, lifter);

        // Assert
        onParticipation.ShouldBe(FullSettings);
        onRegistration.ShouldBe(FullSettings);
    }

    [Fact]
    public async Task Change_IsOnBothRows_OfAWeighedLifter()
    {
        // Arrange
        (string meet, string lifter, decimal limit) = await ClosedMeetWithLifterAsync();
        (await WeighInAsync(_operator, meet, lifter, limit - 1m)).EnsureSuccessStatusCode();

        // Act
        await RackTestApi.ChangeAllAsync(_operator, meet, lifter, FullSettings);
        RackSettings onParticipation = await SettingsAsync(meet, lifter);
        RackSettings onRegistration = await RegistrationSettingsAsync(meet, lifter);

        // Assert
        onParticipation.ShouldBe(FullSettings);
        onRegistration.ShouldBe(FullSettings);
    }

    [Fact]
    public async Task Change_LeavesTheRegistrationsChangeStampAlone()
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);

        // Act
        (await RackTestApi.ChangeAsync(_operator, meet, lifter, RackSetting.SquatRackHeight, FullSettings)).EnsureSuccessStatusCode();

        // Assert
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        Nomination registration = await dbContext.Set<Nomination>().AsNoTracking().SingleAsync(n => n.MeetId == meetId, CancellationToken.None);
        registration.SquatRackHeight.ShouldBe(8);
        registration.ChangedOn.ShouldBeNull();
        registration.ChangedBy.ShouldBeNull();
    }

    [Fact]
    public async Task Change_WorksForALifterWithoutARegistration()
    {
        // Arrange
        (string meet, string lifter) = await MeetWithUnregisteredLifterAsync(BenchpressMeetTypeId);
        RackSettings before = await SettingsAsync(meet, lifter);

        // Act
        HttpResponseMessage response = await RackTestApi.ChangeAsync(_operator, meet, lifter, RackSetting.BenchRackHeight, FullSettings);

        // Assert
        before.ShouldBe(RackSettings.None);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SettingsAsync(meet, lifter)).ShouldBe(RackSettings.None with { BenchRackHeight = 5 });
    }

    [Fact]
    public async Task ResultsPage_CopiesStoredSettings_OfALiftTheMeetNoLongerContests()
    {
        // Arrange
        (string meet, string lifter, decimal limit) = await ClosedMeetWithLifterAsync();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifter, FullSettings);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10, meetTypeId: BenchpressMeetTypeId);

        // Act
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, meet, lifter, limit - 1m);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await SettingsAsync(meet, lifter)).ShouldBe(FullSettings);
    }

    [Fact]
    public async Task Change_KeepsStoredSettings_OfALiftTheMeetNoLongerContests()
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifter, FullSettings);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10, meetTypeId: BenchpressMeetTypeId);

        // Act
        HttpResponseMessage response = await RackTestApi.ChangeAsync(_operator, meet, lifter, RackSetting.BenchRackHeight, OtherSettings);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SettingsAsync(meet, lifter)).ShouldBe(FullSettings with { BenchRackHeight = 6 });
    }

    [Fact]
    public async Task Change_SavesEveryLifter_WhenManyAreChangedAtOnce()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(4);
        foreach ((string slug, decimal limit) in lifters.Take(2))
        {
            (await WeighInAsync(_operator, meet, slug, limit - 1m)).EnsureSuccessStatusCode();
        }

        // Act
        HttpResponseMessage[] responses = await Task.WhenAll(
            from lifter in lifters
            from setting in RackTestApi.All
            select RackTestApi.ChangeAsync(_operator, meet, lifter.Slug, setting, FullSettings));

        // Assert
        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.NoContent);
        (await RackTestApi.ReadAsync(_operator, meet)).Unplaced.Select(l => l.Settings).ShouldBe(Enumerable.Repeat(FullSettings, 4));
    }

    [Theory]
    [InlineData(RackSetting.SquatRackHeight, 0)]
    [InlineData(RackSetting.SquatRackHeight, 100)]
    [InlineData(RackSetting.BenchRackHeight, 0)]
    [InlineData(RackSetting.BenchRackHeight, 100)]
    [InlineData(RackSetting.BenchSafetyHeight, 0)]
    [InlineData(RackSetting.BenchSafetyHeight, 100)]
    [InlineData(RackSetting.BenchBlocksCm, 0)]
    [InlineData(RackSetting.BenchBlocksCm, 100)]
    public async Task Change_ReturnsBadRequest_ForANumberOutsideOneToNinetyNine(RackSetting setting, int value)
    {
        RackSettings settings = new(value, null, null, value, value, value, null);
        await ShouldRefuseAndSaveNothingAsync(setting, settings, ErrorCodes.WeighInRackSettingOutOfRange);
    }

    [Fact]
    public Task Change_ReturnsBadRequest_ForAnUnknownSquatRackPosition() =>
        ShouldRefuseAndSaveNothingAsync(RackSetting.SquatRackPosition, RackSettings.None with { SquatRackPosition = (SquatRackPosition)7 }, ErrorCodes.WeighInRackPositionUnknown);

    [Theory]
    [InlineData(RackSetting.SquatNote)]
    [InlineData(RackSetting.BenchNote)]
    public Task Change_ReturnsBadRequest_ForANoteOfMoreThanOneHundredCharacters(RackSetting setting)
    {
        string note = new('a', 101);
        return ShouldRefuseAndSaveNothingAsync(setting, RackSettings.None with { SquatNote = note, BenchNote = note }, ErrorCodes.WeighInNoteTooLong);
    }

    [Fact]
    public Task Change_ReturnsBadRequest_ForASettingThatDoesNotExist() =>
        ShouldRefuseAndSaveNothingAsync((RackSetting)99, OtherSettings, ErrorCodes.WeighInRackSettingUnknown);

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"setting":null,"settings":{"squatRackHeight":9}}""")]
    [InlineData("""{"settings":{"squatRackHeight":9}}""")]
    public async Task Change_ReturnsBadRequest_WithoutASetting(string json)
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifter, FullSettings);
        using StringContent body = new(json, Encoding.UTF8, "application/json");

        // Act
        HttpResponseMessage response = await _operator.PutAsync($"{RackTestApi.Url(meet)}/{lifter}", body, CancellationToken.None);

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.BadRequest, ErrorCodes.WeighInRackSettingUnknown);
        (await SettingsAsync(meet, lifter)).ShouldBe(FullSettings);
    }

    [Theory]
    [InlineData(BenchpressMeetTypeId, RackSetting.SquatRackHeight)]
    [InlineData(BenchpressMeetTypeId, RackSetting.SquatRackPosition)]
    [InlineData(BenchpressMeetTypeId, RackSetting.SquatNote)]
    [InlineData(DeadliftMeetTypeId, RackSetting.BenchRackHeight)]
    [InlineData(DeadliftMeetTypeId, RackSetting.BenchLiftOff)]
    public async Task Change_ReturnsBadRequest_ForASettingOfALiftTheMeetDoesNotContest(int meetTypeId, RackSetting setting)
    {
        // Arrange
        (string meet, string lifter) = await MeetWithUnregisteredLifterAsync(meetTypeId);

        // Act
        HttpResponseMessage response = await RackTestApi.ChangeAsync(_operator, meet, lifter, setting, FullSettings);

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.BadRequest, ErrorCodes.WeighInLiftNotContested);
        (await SettingsAsync(meet, lifter)).ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task Change_AcceptsALiftOff_InAMeetWithoutTheBenchPress()
    {
        // Arrange
        (string meet, string lifter) = await MeetWithUnregisteredLifterAsync(DeadliftMeetTypeId);

        // Act
        HttpResponseMessage response = await RackTestApi.ChangeAsync(_operator, meet, lifter, RackSetting.BenchLiftOff, RackSettings.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Change_ReturnsNotFound_ForAnAthleteWhoIsNotInTheMeet(bool exists)
    {
        // Arrange
        (string meet, _, _) = await ClosedMeetWithLifterAsync();
        string stranger = exists
            ? await NominationTestApi.CreateLifterAsync(_admin, await ClubAdminTestApi.CreateClubAsync(_admin))
            : $"enginn-{Guid.NewGuid():N}";

        // Act
        HttpResponseMessage response = await RackTestApi.ChangeAsync(_operator, meet, stranger, RackSetting.SquatRackHeight, FullSettings);

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.NotFound, ErrorCodes.PreparationLifterNotFound);
    }

    [Fact]
    public async Task Change_ReturnsNotFound_AfterTheLifterWasWithdrawn()
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();

        // Act
        HttpResponseMessage response = await RegistrationRace.SendWhileRegistrationChangesAsync(
            fixture,
            _admin,
            meet,
            () => RackTestApi.ChangeAsync(_operator, meet, lifter, RackSetting.SquatRackHeight, FullSettings),
            (registration, user) => registration.Withdraw(user, DateTime.UtcNow));

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.NotFound, ErrorCodes.PreparationLifterNotFound);
    }

    [Fact]
    public async Task Change_ReturnsConflictAndSavesNothing_WhenItLosesADeadlock()
    {
        // Arrange
        (string meet, string lifter, decimal limit) = await ClosedMeetWithLifterAsync();
        (await WeighInAsync(_operator, meet, lifter, limit - 1m)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await RegistrationRace.SendIntoDeadlockAsync(
            fixture,
            _admin,
            meet,
            () => RackTestApi.ChangeAsync(_operator, meet, lifter, RackSetting.SquatRackHeight, FullSettings));

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.Conflict, ErrorCodes.PreparationChanged);
        (await SettingsAsync(meet, lifter)).ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task ReturnsConflict_ForAnInternationalMeet()
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null, isInternational: true);

        // Act
        HttpResponseMessage read = await _admin.GetAsync(RackTestApi.Url(meet), CancellationToken.None);
        HttpResponseMessage change = await RackTestApi.ChangeAsync(_admin, meet, "enginn", RackSetting.SquatRackHeight, FullSettings);

        // Assert
        await PreparationTestApi.ShouldFailAsync(read, HttpStatusCode.Conflict, ErrorCodes.PreparationInternationalMeet);
        await PreparationTestApi.ShouldFailAsync(change, HttpStatusCode.Conflict, ErrorCodes.PreparationInternationalMeet);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WithoutASignIn()
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();

        // Act
        HttpResponseMessage read = await _anonymous.GetAsync(RackTestApi.Url(meet), CancellationToken.None);
        HttpResponseMessage change = await RackTestApi.ChangeAsync(_anonymous, meet, lifter, RackSetting.SquatRackHeight, FullSettings);

        // Assert
        read.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        change.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SettingsAsync(meet, lifter)).ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task ReturnsForbidden_ForAUserWhoIsNeitherAnAdminNorAMeetOperator()
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();
        using HttpClient user = fixture.CreateNonAdminAuthorizedHttpClient();

        // Act
        HttpResponseMessage read = await user.GetAsync(RackTestApi.Url(meet), CancellationToken.None);
        HttpResponseMessage change = await RackTestApi.ChangeAsync(user, meet, lifter, RackSetting.SquatRackHeight, FullSettings);

        // Assert
        await ShouldBeForbiddenAsync(read, "MeetOperators.Forbidden");
        await ShouldBeForbiddenAsync(change, "MeetOperators.Forbidden");
        (await SettingsAsync(meet, lifter)).ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task ReturnsMeetEnded_ForAMeetOperatorAfterTheLastDay()
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: -1);

        // Act
        HttpResponseMessage read = await _operator.GetAsync(RackTestApi.Url(meet), CancellationToken.None);
        HttpResponseMessage change = await RackTestApi.ChangeAsync(_operator, meet, lifter, RackSetting.SquatRackHeight, FullSettings);

        // Assert
        await ShouldBeForbiddenAsync(read, "MeetOperators.MeetEnded");
        await ShouldBeForbiddenAsync(change, "MeetOperators.MeetEnded");
        (await RackTestApi.ReadLifterAsync(_admin, meet, lifter)).Settings.ShouldBe(RackSettings.None);
    }

    [Fact]
    public async Task Get_ListsEachGroupInLotOrder_AndLiftersWithoutAGroupApart()
    {
        // Arrange
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(3);
        (await _operator.PostAsync($"/meets/{meet}/preparation/lots", null, CancellationToken.None)).EnsureSuccessStatusCode();
        (await _operator.PostAsync($"/meets/{meet}/preparation/groups/proposal", null, CancellationToken.None)).EnsureSuccessStatusCode();
        (await _operator.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifters[2].Slug], null), CancellationToken.None)).EnsureSuccessStatusCode();
        string title = (await _admin.GetFromJsonAsync<MeetDetails>($"/meets/{meet}", CancellationToken.None))!.Title;

        // Act
        MeetRacks racks = await RackTestApi.ReadAsync(_operator, meet);

        // Assert
        racks.MeetTitle.ShouldBe(title);
        racks.Disciplines.ShouldBe([Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
        RackGroup group = racks.Groups.ShouldHaveSingleItem();
        group.Number.ShouldBe(1);
        group.Lifters.Select(l => l.AthleteSlug).ShouldBe([lifters[0].Slug, lifters[1].Slug], ignoreOrder: true);
        group.Lifters.Select(l => l.LotNo).ShouldBeInOrder();
        RackLifter unplaced = racks.Unplaced.ShouldHaveSingleItem();
        unplaced.AthleteSlug.ShouldBe(lifters[2].Slug);
        unplaced.Name.ShouldNotBeNullOrWhiteSpace();
        unplaced.ClassLabel.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Get_GivesEachGroupTheNumberOfItsPlatform()
    {
        // Arrange
        (string meet, _) = await ClosedMeetWithLiftersAsync(1);
        int firstPlatform = await PreparationTestApi.AddPlatformAsync(_operator, meet);
        int secondPlatform = await PreparationTestApi.AddPlatformAsync(_operator, meet);
        await PreparationTestApi.AddGroupAsync(_operator, meet, firstPlatform);
        await PreparationTestApi.AddGroupAsync(_operator, meet, secondPlatform);

        // Act
        MeetRacks racks = await RackTestApi.ReadAsync(_operator, meet);

        // Assert
        racks.Groups.OrderBy(g => g.Number).Select(g => g.PlatformNumber).ShouldBe([1, 2]);
    }

    [Fact]
    public async Task Change_ReachesTheLoadersScreenThroughTheStream_AndUndoLeavesIt()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await LivePlatformTestApi.RunningMeetAsync(_admin, _operator, [[100m, 60m, 120m]], groups: 1);
        List<MeetDisplayLink> links = (await _operator.GetFromJsonAsync<List<MeetDisplayLink>>($"/meets/{meet}/displays", CancellationToken.None))!;
        await using DisplayStream stream = await DisplayStream.OpenAsync(_anonymous, links.ShouldHaveSingleItem().Key);
        (await stream.NextAsync()).ShouldNotBeNull();

        // Act
        (await RackTestApi.ChangeAsync(_operator, meet, lifters[0].Slug, RackSetting.SquatRackHeight, FullSettings)).EnsureSuccessStatusCode();
        DisplayState? state = await stream.NextAsync();
        HttpResponseMessage undo = await _operator.PostAsync($"/meets/{meet}/platforms/1/undo", null, CancellationToken.None);

        // Assert
        state.ShouldNotBeNull().Current.ShouldNotBeNull().Settings.SquatRackHeight.ShouldBe(8);
        await PreparationTestApi.ShouldFailAsync(undo, HttpStatusCode.Conflict, ErrorCodes.PlatformsNothingToUndo);
        (await SettingsAsync(meet, lifters[0].Slug)).SquatRackHeight.ShouldBe(8);
    }

    [Fact]
    public async Task AnonymousReads_ReturnNoSetting()
    {
        // Arrange
        (string meet, string lifter, decimal limit) = await ClosedMeetWithLifterAsync();
        (await WeighInAsync(_operator, meet, lifter, limit - 1m)).EnsureSuccessStatusCode();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifter, FullSettings);

        // Act
        string[] bodies =
        [
            await _anonymous.GetStringAsync($"/meets/{meet}", CancellationToken.None),
            await _anonymous.GetStringAsync($"/meets/{meet}/participations", CancellationToken.None),
        ];

        // Assert
        foreach (string body in bodies)
        {
            body.ShouldNotContain("kubbum");
            body.ShouldNotContain("RackHeight", Case.Insensitive);
        }
    }

    private static Task<HttpResponseMessage> WeighInAsync(HttpClient client, string meet, string lifter, decimal bodyWeight) =>
        client.PutAsJsonAsync($"/meets/{meet}/preparation/weigh-in/{lifter}", new WeighInCommand(bodyWeight, [], Confirmed: true), CancellationToken.None);

    private static async Task ShouldBeForbiddenAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken.None));
        problem.RootElement.GetProperty("title").GetString().ShouldBe(code);
    }

    private async Task ShouldRefuseAndSaveNothingAsync(RackSetting setting, RackSettings settings, string code)
    {
        // Arrange
        (string meet, string lifter, _) = await ClosedMeetWithLifterAsync();
        await RackTestApi.ChangeAllAsync(_operator, meet, lifter, FullSettings);

        // Act
        HttpResponseMessage response = await RackTestApi.ChangeAsync(_operator, meet, lifter, setting, settings);

        // Assert
        await PreparationTestApi.ShouldFailAsync(response, HttpStatusCode.BadRequest, code);
        (await SettingsAsync(meet, lifter)).ShouldBe(FullSettings);
    }

    private async Task<RackSettings> SettingsAsync(string meet, string lifter) => (await RackTestApi.ReadLifterAsync(_admin, meet, lifter)).Settings;

    // The settings on the registration of the meet's only lifter, which the racks list once the participation is removed.
    private async Task<RackSettings> RegistrationSettingsAsync(string meet, string lifter)
    {
        int meetId = await NominationTestApi.MeetIdAsync(_admin, meet);
        MeetWeighIn weighIn = (await _operator.GetFromJsonAsync<MeetWeighIn>($"/meets/{meet}/preparation/weigh-in", CancellationToken.None))!;
        int participationId = weighIn.Unplaced.Single(l => l.AthleteSlug == lifter).ParticipationId!.Value;
        (await _admin.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None)).EnsureSuccessStatusCode();
        RackLifter waiting = await RackTestApi.ReadLifterAsync(_operator, meet, lifter);
        waiting.IsWeighedIn.ShouldBeFalse();
        return waiting.Settings;
    }

    // A meet that takes no registrations, with one lifter weighed in on the results page.
    private async Task<(string Meet, string Lifter)> MeetWithUnregisteredLifterAsync(int meetTypeId)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(NominationTestApi.Today.AddDays(10))
            .WithMeetTypeId(meetTypeId)
            .Build();
        HttpResponseMessage created = await _admin.PostAsJsonAsync("/meets", command, CancellationToken.None);
        created.EnsureSuccessStatusCode();
        string meet = created.Headers.Location!.ToString().TrimStart('/');
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (await NominationTestApi.WeighInAsync(_admin, meet, lifter, 80m)).EnsureSuccessStatusCode();
        return (meet, lifter);
    }

    private async Task<(string Meet, string Lifter, decimal Limit)> ClosedMeetWithLifterAsync()
    {
        (string meet, List<(string Slug, decimal Limit)> lifters) = await ClosedMeetWithLiftersAsync(1);
        return (meet, lifters[0].Slug, lifters[0].Limit);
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
