using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

[Collection(nameof(NominationsCollection))]
public sealed class NominationGlobalAdminTests(CollectionFixture fixture) : IAsyncDisposable
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly List<ClaimTestUser> _users = [];

    private static DateOnly Today => NominationTestApi.Today;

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
    public async Task GlobalAdmin_RegistersAfterDeadline_AndMarksRegistration()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 10, opensInDays: -30);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(_admin, meet, lifter, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        CreatedNomination? created = await response.Content.ReadFromJsonAsync<CreatedNomination>(CancellationToken.None);
        Nomination nomination = await NominationTestApi.GetNominationAsync(fixture, created!.NominationId);
        nomination.RegisteredAfterDeadline.ShouldBeTrue();
        nomination.HasBoardExemption.ShouldBeFalse();
    }

    [Fact]
    public async Task GlobalAdmin_RegistersBeforeDeadline_WithoutLateMark()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(_admin, meet, lifter, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        AllMeetNominations page = await NominationTestApi.ReadAllAsync(_admin, meet);
        page.Registered.ShouldHaveSingleItem().Marks.RegisteredAfterDeadline.ShouldBeFalse();
    }

    [Theory]
    [InlineData(30, 1, ErrorCodes.NominationsRegistrationNotOpen)]
    [InlineData(1, -30, null)]
    [InlineData(0, -30, null)]
    [InlineData(-1, -30, ErrorCodes.NominationsRegistrationClosed)]
    public async Task GlobalAdminWindow_RunsFromOpeningDayThroughLastDay(int startsInDays, int opensInDays, string? expectedCode)
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string openMeet = await NominationTestApi.CreateMeetAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays, opensInDays);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, openMeet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(_admin, meet, lifter, "open", weightCategoryId);

        // Assert
        if (expectedCode is null)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Created);
        }
        else
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await ReadErrorCodeAsync(response)).ShouldBe(expectedCode);
        }
    }

    [Fact]
    public async Task GlobalAdmin_RegistersOnMeetDay_MarksLate_AndLifterIsWeighedIn()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 0, opensInDays: -30);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        (int nominationId, decimal limit) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);

        // Assert
        Nomination nomination = await NominationTestApi.GetNominationAsync(fixture, nominationId);
        nomination.RegisteredAfterDeadline.ShouldBeTrue();
        (await NominationTestApi.ReadAwaitingWeighInAsync(_admin, meet)).ShouldHaveSingleItem();
        AllMeetNominations page = await NominationTestApi.ReadAllAsync(_admin, meet);
        page.CanRegister.ShouldBeTrue();
        HttpResponseMessage weighIn = await NominationTestApi.WeighInAsync(_admin, meet, lifter, limit - 1m, "open");
        weighIn.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await NominationTestApi.ReadAwaitingWeighInAsync(_admin, meet)).ShouldBeEmpty();
    }

    [Fact]
    public async Task LateMark_StaysWhenMeetIsMovedLater()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 10, opensInDays: -30);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter);
        (await NominationTestApi.PostAsync(_admin, meet, lifter, "open", weightCategoryId)).EnsureSuccessStatusCode();

        // Act
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 40);

        // Assert
        AllMeetNominations page = await NominationTestApi.ReadAllAsync(_admin, meet);
        page.Registered.ShouldHaveSingleItem().Marks.RegisteredAfterDeadline.ShouldBeTrue();
    }

    [Fact]
    public async Task GlobalAdmin_IsRefusedLifterWithoutClub_WithoutBoardExemption()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await RemoveClubHistoryAsync(lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(_admin, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsMembershipTooShort);
    }

    [Fact]
    public async Task GlobalAdmin_RegistersLifterWithoutClub_WithBoardExemption()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await RemoveClubHistoryAsync(lifter);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostWithExemptionAsync(_admin, meet, lifter, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        AdminRegisteredLifter registered = (await NominationTestApi.ReadAllAsync(_admin, meet)).Registered.ShouldHaveSingleItem();
        registered.ClubTitle.ShouldBeNull();
        registered.Marks.HasBoardExemption.ShouldBeTrue();
        registered.Marks.Ineligibility.ShouldBeEmpty();
    }

    [Fact]
    public async Task GlobalAdmin_RegistersTooYoungLifter_WithBoardExemption()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, dateOfBirth: new DateOnly(Today.AddDays(30).Year - 13, 1, 1));
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter, "subjunior");

        // Act
        HttpResponseMessage response = await NominationTestApi.PostWithExemptionAsync(_admin, meet, lifter, "subjunior", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        CreatedNomination? created = await response.Content.ReadFromJsonAsync<CreatedNomination>(CancellationToken.None);
        (await NominationTestApi.GetNominationAsync(fixture, created!.NominationId)).HasBoardExemption.ShouldBeTrue();
    }

    [Fact]
    public async Task BoardExemption_IsNotKept_WhenNoRuleNeededIt()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostWithExemptionAsync(_admin, meet, lifter, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        CreatedNomination? created = await response.Content.ReadFromJsonAsync<CreatedNomination>(CancellationToken.None);
        (await NominationTestApi.GetNominationAsync(fixture, created!.NominationId)).HasBoardExemption.ShouldBeFalse();
    }

    [Fact]
    public async Task GlobalAdmin_RegistersLifterWithoutKennitala_AndPageShowsItMissing()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, withKennitala: false);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(_admin, meet, lifter, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        AdminRegisteredLifter registered = (await NominationTestApi.ReadAllAsync(_admin, meet)).Registered.ShouldHaveSingleItem();
        registered.Kennitala.ShouldBeNull();
        registered.Marks.KennitalaMissing.ShouldBeTrue();
    }

    [Fact]
    public async Task AllClubsPage_CarriesKennitalaAndClub()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        AthleteKennitala? saved = await _admin.GetFromJsonAsync<AthleteKennitala>($"/athletes/{lifter}/kennitala", CancellationToken.None);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter);
        (await NominationTestApi.PostAsync(_admin, meet, lifter, "open", weightCategoryId)).EnsureSuccessStatusCode();

        // Act
        AllMeetNominations page = await NominationTestApi.ReadAllAsync(_admin, meet);

        // Assert
        AdminRegisteredLifter registered = page.Registered.ShouldHaveSingleItem();
        registered.Kennitala.ShouldBe(saved!.Kennitala);
        registered.ClubTitle.ShouldNotBeNull();
        registered.Marks.KennitalaMissing.ShouldBeFalse();
        page.CanRegister.ShouldBeTrue();
    }

    [Fact]
    public async Task Ban_IsNotBypassed_ByBoardExemption()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await BanAsync(lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostWithExemptionAsync(_admin, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsAthleteBanned);
    }

    [Fact]
    public async Task MeetsAgeGroups_AreNotBypassed_ByBoardExemption()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, ageGroups: MeetAgeGroups.Masters);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostWithExemptionAsync(_admin, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsAgeGroupNotOffered);
    }

    [Fact]
    public async Task ExistingRegistration_IsNotBypassed_ByGlobalAdmin()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter);
        (await NominationTestApi.PostAsync(_admin, meet, lifter, "open", weightCategoryId)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await NominationTestApi.PostWithExemptionAsync(_admin, meet, lifter, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsAlreadyRegistered);
    }

    [Fact]
    public async Task ClubAdmin_IsForbiddenToSetBoardExemption()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-5));

        // Act
        HttpResponseMessage response = await NominationTestApi.PostWithExemptionAsync(clubAdmin.Client, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ClubAdmin_StillCannotRegisterLifterWithoutKennitala()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, withKennitala: false);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsKennitalaMissing);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(-3)]
    public async Task GlobalAdmin_ChangesClassAfterChangeDeadline_WithoutLateMark(int startsInDays)
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays);
        int otherWeightCategoryId = (await NominationTestApi.ReadAllAsync(_admin, meet)).Registered.Single()
            .Options.Single(o => o.Slug == "open").WeightCategories[1].WeightCategoryId;

        // Act
        HttpResponseMessage response = await NominationTestApi.PutAsync(_admin, meet, nominationId, "open", otherWeightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Nomination nomination = await NominationTestApi.GetNominationAsync(fixture, nominationId);
        nomination.WeightCategoryId.ShouldBe(otherWeightCategoryId);
        nomination.RegisteredAfterDeadline.ShouldBeFalse();
    }

    [Fact]
    public async Task ClubAdmin_StillCannotChangeClassAfterChangeDeadline()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        int weightCategoryId = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single().WeightCategoryId;
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10);

        // Act
        HttpResponseMessage response = await NominationTestApi.PutAsync(clubAdmin.Client, meet, nominationId, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsWeightClassChangesClosed);
    }

    [Fact]
    public async Task AllClubsPage_KeepsKennitalaMissing_AndRefusesChange_WhenLifterHasParticipation()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, withKennitala: false);
        await RegisterAsAdminAsync(meet, lifter);
        await AddParticipationAsync(meet, lifter);

        // Act
        AllMeetNominations page = await NominationTestApi.ReadAllAsync(_admin, meet);

        // Assert
        AdminRegisteredLifter registered = page.Registered.ShouldHaveSingleItem();
        registered.Marks.KennitalaMissing.ShouldBeTrue();
        registered.CanChange.ShouldBeFalse();
    }

    [Fact]
    public async Task GlobalAdmin_CannotChangeLifterWithParticipation()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await RegisterAsAdminAsync(meet, lifter);
        int weightCategoryId = (await NominationTestApi.ReadAllAsync(_admin, meet)).Registered.Single().WeightCategoryId;
        await AddParticipationAsync(meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PutAsync(_admin, meet, nominationId, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsHasParticipation);
    }

    [Fact]
    public async Task GlobalAdmin_RemovesRegistration_AndKeepsReason()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.RemoveAsync(_admin, meet, nominationId, "  Í keppnisbanni  ");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Nomination nomination = await NominationTestApi.GetNominationAsync(fixture, nominationId);
        nomination.WithdrawnOn.ShouldNotBeNull();
        nomination.WithdrawnBy.ShouldNotBeNull();
        nomination.RemovalReason.ShouldBe("Í keppnisbanni");
    }

    [Fact]
    public async Task ClubPage_ShowsRemovalReason()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        (await NominationTestApi.RemoveAsync(_admin, meet, nominationId, "Í keppnisbanni")).EnsureSuccessStatusCode();

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Registered.ShouldBeEmpty();
        RemovedLifter removed = page.Removed.ShouldHaveSingleItem();
        removed.NominationId.ShouldBe(nominationId);
        removed.Reason.ShouldBe("Í keppnisbanni");
    }

    [Fact]
    public async Task ClubPage_DoesNotListWithdrawnRegistrationAsRemoved()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        (await NominationTestApi.DeleteAsync(clubAdmin.Client, meet, nominationId)).EnsureSuccessStatusCode();

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Removed.ShouldBeEmpty();
    }

    [Fact]
    public async Task ClubPage_LeavesOutRemoval_WhenLifterIsRegisteredAgain()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        (await NominationTestApi.RemoveAsync(_admin, meet, nominationId, "Rangur flokkur")).EnsureSuccessStatusCode();
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Removed.ShouldBeEmpty();
        page.Registered.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Removal_ReturnsBadRequest_WithoutReason(string? reason)
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await RegisterAsAdminAsync(meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.RemoveAsync(_admin, meet, nominationId, reason!);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsRemovalReasonRequired);
        (await NominationTestApi.GetNominationAsync(fixture, nominationId)).WithdrawnOn.ShouldBeNull();
    }

    [Theory]
    [InlineData(200, HttpStatusCode.NoContent)]
    [InlineData(201, HttpStatusCode.BadRequest)]
    public async Task Removal_AcceptsReasonOfAtMostTwoHundredCharacters(int length, HttpStatusCode expected)
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await RegisterAsAdminAsync(meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.RemoveAsync(_admin, meet, nominationId, new string('a', length));

        // Assert
        response.StatusCode.ShouldBe(expected);
    }

    [Fact]
    public async Task Removal_ReturnsConflict_WhenLifterHasParticipation()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await RegisterAsAdminAsync(meet, lifter);
        await AddParticipationAsync(meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.RemoveAsync(_admin, meet, nominationId, "Mætti ekki");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsHasParticipation);
    }

    [Fact]
    public async Task Removal_IsAllowedAfterMeet()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await RegisterAsAdminAsync(meet, lifter);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: -3);

        // Act
        HttpResponseMessage response = await NominationTestApi.RemoveAsync(_admin, meet, nominationId, "Mætti ekki");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Removal_IsForbiddenToClubAdmin()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.RemoveAsync(clubAdmin.Client, meet, nominationId, "Reason");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await NominationTestApi.GetNominationAsync(fixture, nominationId)).WithdrawnOn.ShouldBeNull();
    }

    [Theory]
    [InlineData("all")]
    [InlineData("check?athlete=x")]
    public async Task AdminOnlyReads_AreForbiddenToClubAdmin(string path)
    {
        // Arrange
        (_, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        HttpResponseMessage response = await clubAdmin.Client.GetAsync($"/meets/{meet}/nominations/{path}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task NewBan_ShowsAsIneligibility_ToGlobalAdminAndClub()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);

        // Act
        await BanAsync(lifter);

        // Assert
        (await NominationTestApi.ReadAllAsync(_admin, meet)).Registered.Single().Marks.Ineligibility
            .ShouldBe([ErrorCodes.NominationsAthleteBanned]);
        (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single().Marks.Ineligibility
            .ShouldBe([ErrorCodes.NominationsAthleteBanned]);
    }

    [Fact]
    public async Task NewClubHistoryEntry_ShowsAsIneligibility()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        int countryClubId = await ClubAdminTestApi.CreateClubAsync(_admin, countryCode: "NOR");
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await RegisterAsAdminAsync(meet, lifter);

        // Act
        (await AthleteClaimTestApi.AddClubHistoryEntryAsync(_admin, lifter, countryClubId, Today.AddDays(-5))).EnsureSuccessStatusCode();

        // Assert
        NominationMarks marks = (await NominationTestApi.ReadAllAsync(_admin, meet)).Registered.Single().Marks;
        marks.Ineligibility.ShouldBe([ErrorCodes.NominationsMembershipTooShort]);
        marks.JoinedOn.ShouldBeNull();
    }

    [Fact]
    public async Task ExemptedRule_DoesNotShowAsIneligibility()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-5));
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter);

        // Act
        (await NominationTestApi.PostWithExemptionAsync(_admin, meet, lifter, "open", weightCategoryId)).EnsureSuccessStatusCode();

        // Assert
        (await NominationTestApi.ReadAllAsync(_admin, meet)).Registered.Single().Marks.Ineligibility.ShouldBeEmpty();
    }

    [Fact]
    public async Task Check_OffersBoardExemption_ForLifterWithTooShortMembership()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-5), withKennitala: false);

        // Act
        NominationCandidateCheck check = await NominationTestApi.CheckAsync(_admin, meet, lifter);

        // Assert
        check.Refusals.ShouldBe([ErrorCodes.NominationsMembershipTooShort]);
        check.NeedsBoardExemption.ShouldBeTrue();
        check.Options.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Check_OffersNoBoardExemption_WhenBanAlsoRefuses()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-5));
        await BanAsync(lifter);

        // Act
        NominationCandidateCheck check = await NominationTestApi.CheckAsync(_admin, meet, lifter);

        // Assert
        check.Refusals.ShouldBe([ErrorCodes.NominationsMembershipTooShort, ErrorCodes.NominationsAthleteBanned]);
        check.NeedsBoardExemption.ShouldBeFalse();
        check.Options.ShouldBeEmpty();
    }

    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken.None));
        return body.RootElement.TryGetProperty("code", out JsonElement code) ? code.GetString() : null;
    }

    private async Task<int> RegisterAsAdminAsync(string meet, string lifter)
    {
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter);
        HttpResponseMessage response = await NominationTestApi.PostAsync(_admin, meet, lifter, "open", weightCategoryId);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreatedNomination>(CancellationToken.None))!.NominationId;
    }

    private async Task AddParticipationAsync(string meet, string lifter)
    {
        MeetDetails? details = await _admin.GetFromJsonAsync<MeetDetails>($"/meets/{meet}", CancellationToken.None);
        (await _admin.PostAsJsonAsync(
            $"/meets/{details!.MeetId}/participants",
            new AddParticipantCommand(lifter, 80m, "open"),
            CancellationToken.None)).EnsureSuccessStatusCode();
    }

    private Task BanAsync(string lifter)
    {
        DateTime from = Today.ToDateTime(TimeOnly.MinValue);
        DateTime to = Today.AddDays(60).ToDateTime(TimeOnly.MinValue);
        return fixture.ExecuteSqlAsync(
            $"INSERT INTO Bans (AthleteId, FromDate, ToDate) SELECT AthleteId, {from}, {to} FROM Athletes WHERE Slug = {lifter}");
    }

    // POST /athletes requires a club; only athletes registered before that rule have none (docs/testing.md § Test data seeding).
    private Task RemoveClubHistoryAsync(string lifter) =>
        fixture.ExecuteSqlAsync($"DELETE FROM ClubHistory WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {lifter})");

    private async Task<(int ClubId, ClaimTestUser ClubAdmin)> CreateClubWithAdminAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser clubAdmin = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(clubAdmin);
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);
        return (clubId, clubAdmin);
    }
}
