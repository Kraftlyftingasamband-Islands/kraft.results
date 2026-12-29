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
public sealed class NominationTests(CollectionFixture fixture) : IAsyncDisposable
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
    public async Task ClubAdmin_RegistersLifterOfOwnClub()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int weightCategoryId = await NominationTestApi.OfferedWeightCategoryIdAsync(clubAdmin.Client, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        CreatedNomination? created = await response.Content.ReadFromJsonAsync<CreatedNomination>(CancellationToken.None);
        Nomination nomination = await NominationTestApi.GetNominationAsync(fixture, created!.NominationId);
        nomination.WeightCategoryId.ShouldBe(weightCategoryId);
        nomination.RegisteredBy.ShouldBe(clubAdmin.Command.UserName);
        nomination.WithdrawnOn.ShouldBeNull();
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);
        page.Registered.ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifter);
        page.Others.ShouldNotContain(l => l.AthleteSlug == lifter);
    }

    [Theory]
    [InlineData(30, 1, ErrorCodes.NominationsRegistrationNotOpen)]
    [InlineData(30, 0, null)]
    [InlineData(21, -1, null)]
    [InlineData(20, -1, ErrorCodes.NominationsRegistrationClosed)]
    public async Task RegistrationWindow_RunsFromOpeningDayThroughTwentyFirstDayBeforeMeet(int startsInDays, int opensInDays, string? expectedCode)
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string openMeet = await NominationTestApi.CreateMeetAsync(_admin);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays, opensInDays);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int weightCategoryId = await NominationTestApi.OfferedWeightCategoryIdAsync(clubAdmin.Client, openMeet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", weightCategoryId);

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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReturnsConflict_WhenMeetTakesNoRegistrations(bool isInternational)
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null, isInternational: isInternational);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsMeetTakesNoRegistrations);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenLifterIsInAnotherClubOnMeetDate()
    {
        // Arrange
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (_, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, otherClubId);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadProblemTitleAsync(response)).ShouldBe(ErrorCodes.NominationsAthleteNotInClub);
    }

    [Fact]
    public async Task ReturnsConflict_WhenLifterJoinedLessThanThreeMonthsBeforeChampionship()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-40));

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsMembershipTooShort);
    }

    [Fact]
    public async Task RegistersLifterWhoJoinedMoreThanOneMonthBeforeOrdinaryMeet()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-40));
        int weightCategoryId = await NominationTestApi.OfferedWeightCategoryIdAsync(clubAdmin.Client, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task SwitchBetweenIcelandicClubs_DoesNotRestartMembership()
    {
        // Arrange
        int formerClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, formerClubId);
        (await AthleteClaimTestApi.AddClubHistoryEntryAsync(_admin, lifter, clubId, Today.AddDays(-10))).EnsureSuccessStatusCode();
        int weightCategoryId = await NominationTestApi.OfferedWeightCategoryIdAsync(clubAdmin.Client, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ReturnsConflict_WhenLifterCameFromCountryClubTooRecently()
    {
        // Arrange
        int countryClubId = await ClubAdminTestApi.CreateClubAsync(_admin, countryCode: "NOR");
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, countryClubId);
        (await AthleteClaimTestApi.AddClubHistoryEntryAsync(_admin, lifter, clubId, Today.AddDays(-10))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsMembershipTooShort);
    }

    [Fact]
    public async Task ReturnsConflict_WhenLifterIsBannedOnMeetDate()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        DateTime from = Today.ToDateTime(TimeOnly.MinValue);
        DateTime to = Today.AddDays(60).ToDateTime(TimeOnly.MinValue);
        await fixture.ExecuteSqlAsync(
            $"INSERT INTO Bans (AthleteId, FromDate, ToDate) SELECT AthleteId, {from}, {to} FROM Athletes WHERE Slug = {lifter}");

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsAthleteBanned);
    }

    [Fact]
    public async Task ReturnsConflict_WhenLifterTurnsThirteenInMeetYear()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        DateOnly meetDate = Today.AddDays(30);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, dateOfBirth: new DateOnly(meetDate.Year - 13, 1, 1));

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "subjunior", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsTooYoung);
    }

    [Fact]
    public async Task ReturnsConflict_WhenLifterHasNoDateOfBirth()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, withKennitala: false);
        await fixture.ExecuteSqlAsync($"UPDATE Athletes SET DateOfBirth = NULL WHERE Slug = {lifter}");

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsDateOfBirthMissing);
    }

    [Fact]
    public async Task ReturnsConflict_WhenMeetIsNotForLiftersAgeGroups()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, ageGroups: MeetAgeGroups.Juniors);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsAgeGroupNotOffered);
    }

    [Fact]
    public async Task ReturnsConflict_WhenLifterIsAlreadyRegistered()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int weightCategoryId = await NominationTestApi.OfferedWeightCategoryIdAsync(clubAdmin.Client, meet, lifter);
        (await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", weightCategoryId)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsAlreadyRegistered);
    }

    [Fact]
    public async Task ReturnsConflict_WhenLifterHasParticipationInMeet()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        MeetDetails? details = await _admin.GetFromJsonAsync<MeetDetails>($"/meets/{meet}", CancellationToken.None);
        (await _admin.PostAsJsonAsync(
            $"/meets/{details!.MeetId}/participants",
            new AddParticipantCommand(lifter, 80m, "open"),
            CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", 0);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsAlreadyRegistered);
    }

    [Fact]
    public async Task ReturnsConflict_WhenLifterHasNoKennitala()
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

    [Fact]
    public async Task ReturnsBadRequest_WhenAgeCategoryIsNotOfferedToLifter()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int weightCategoryId = await NominationTestApi.OfferedWeightCategoryIdAsync(clubAdmin.Client, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "masters1", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsAgeCategoryNotOffered);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenWeightCategoryIsNotOfferedToLifter()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string man = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string woman = await CreateWomanAsync(clubId);
        int womensWeightCategoryId = await NominationTestApi.OfferedWeightCategoryIdAsync(clubAdmin.Client, meet, woman);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, man, "open", womensWeightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsWeightCategoryNotOffered);
    }

    [Fact]
    public async Task Page_OffersWeightClassesOfLiftersGenderOnly()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string man = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string woman = await CreateWomanAsync(clubId);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        IEnumerable<int> mens = page.Others.Single(l => l.AthleteSlug == man).Options.Single().WeightCategories.Select(w => w.WeightCategoryId);
        IEnumerable<int> womens = page.Others.Single(l => l.AthleteSlug == woman).Options.Single().WeightCategories.Select(w => w.WeightCategoryId);
        mens.ShouldNotBeEmpty();
        mens.Intersect(womens).ShouldBeEmpty();
    }

    [Fact]
    public async Task ClubAdmin_WithdrawsRegistration_AndKeepsTheRecord()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.DeleteAsync(clubAdmin.Client, meet, nominationId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Nomination nomination = await NominationTestApi.GetNominationAsync(fixture, nominationId);
        nomination.WithdrawnOn.ShouldNotBeNull();
        nomination.WithdrawnBy.ShouldBe(clubAdmin.Command.UserName);
        nomination.RegisteredBy.ShouldBe(clubAdmin.Command.UserName);
    }

    [Fact]
    public async Task WithdrawnLifter_CanBeRegisteredAgainBeforeDeadline()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        (await NominationTestApi.DeleteAsync(clubAdmin.Client, meet, nominationId)).EnsureSuccessStatusCode();
        int weightCategoryId = await NominationTestApi.OfferedWeightCategoryIdAsync(clubAdmin.Client, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenAdminOfAnotherClubWithdraws()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        (_, ClaimTestUser otherClubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.DeleteAsync(otherClubAdmin.Client, meet, nominationId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await NominationTestApi.GetNominationAsync(fixture, nominationId)).WithdrawnOn.ShouldBeNull();
    }

    [Fact]
    public async Task ClubAdmin_ChangesWeightClass_AndKeepsWhoChangedIt()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        RegisteredLifter registered = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single();
        int otherWeightCategoryId = registered.Options.Single(o => o.Slug == "open").WeightCategories[1].WeightCategoryId;

        // Act
        HttpResponseMessage response = await NominationTestApi.PutAsync(clubAdmin.Client, meet, nominationId, "open", otherWeightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Nomination nomination = await NominationTestApi.GetNominationAsync(fixture, nominationId);
        nomination.WeightCategoryId.ShouldBe(otherWeightCategoryId);
        nomination.ChangedBy.ShouldBe(clubAdmin.Command.UserName);
        nomination.ChangedOn.ShouldNotBeNull();
        nomination.RegisteredBy.ShouldBe(clubAdmin.Command.UserName);
    }

    [Fact]
    public async Task NewRegistration_HasNeverBeenChanged()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);

        // Assert
        Nomination nomination = await NominationTestApi.GetNominationAsync(fixture, nominationId);
        nomination.ChangedOn.ShouldBeNull();
        nomination.ChangedBy.ShouldBeNull();
    }

    [Fact]
    public async Task ClubAdmin_ChangesAgeCategory()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, dateOfBirth: JuniorDateOfBirth());
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        RegisteredLifter registered = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single();
        NominationAgeCategoryOption junior = registered.Options.Single(o => o.Slug == "junior");

        // Act
        HttpResponseMessage response = await NominationTestApi.PutAsync(
            clubAdmin.Client, meet, nominationId, "junior", junior.WeightCategories[0].WeightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        RegisteredLifter changed = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single();
        changed.AgeCategorySlug.ShouldBe("junior");
        changed.WeightCategoryId.ShouldBe(junior.WeightCategories[0].WeightCategoryId);
    }

    [Theory]
    [InlineData(14, null)]
    [InlineData(13, ErrorCodes.NominationsWeightClassChangesClosed)]
    public async Task Change_IsOpenThroughFourteenthDayBeforeMeet(int startsInDays, string? expectedCode)
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        int weightCategoryId = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single()
            .Options.Single(o => o.Slug == "open").WeightCategories[1].WeightCategoryId;
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays);

        // Act
        HttpResponseMessage response = await NominationTestApi.PutAsync(clubAdmin.Client, meet, nominationId, "open", weightCategoryId);

        // Assert
        if (expectedCode is null)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
        else
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await ReadErrorCodeAsync(response)).ShouldBe(expectedCode);
        }
    }

    [Theory]
    [InlineData(14, true)]
    [InlineData(13, false)]
    public async Task Page_OffersChangeThroughFourteenthDayBeforeMeet(int startsInDays, bool expected)
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Registered.Single().CanChange.ShouldBe(expected);
    }

    [Fact]
    public async Task ReturnsConflict_WhenChangedLifterHasParticipationInMeet()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        int weightCategoryId = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single().WeightCategoryId;
        MeetDetails? details = await _admin.GetFromJsonAsync<MeetDetails>($"/meets/{meet}", CancellationToken.None);
        (await _admin.PostAsJsonAsync(
            $"/meets/{details!.MeetId}/participants",
            new AddParticipantCommand(lifter, 80m, "open"),
            CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await NominationTestApi.PutAsync(clubAdmin.Client, meet, nominationId, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsHasParticipation);
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);
        page.Registered.Single().CanChange.ShouldBeFalse();
    }

    [Fact]
    public async Task Page_MarksParticipation_WhenLifterHasResultInMeet()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        MeetDetails? details = await _admin.GetFromJsonAsync<MeetDetails>($"/meets/{meet}", CancellationToken.None);
        (await _admin.PostAsJsonAsync(
            $"/meets/{details!.MeetId}/participants",
            new AddParticipantCommand(lifter, 80m, "open"),
            CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Registered.Single().HasParticipation.ShouldBeTrue();
    }

    [Fact]
    public async Task Page_DoesNotMarkParticipation_WhenOnlyChangeDeadlineHasPassed()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        await NominationTestApi.MoveMeetAsync(_admin, meet, 13);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        RegisteredLifter registered = page.Registered.Single();
        registered.CanChange.ShouldBeFalse();
        registered.HasParticipation.ShouldBeFalse();
    }

    [Fact]
    public async Task Page_ShowsKennitalaMissing_AfterChangeDeadline_AndNotAfterClubSavesIt()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        DateOnly born = NominationTestApi.AdultDateOfBirth();
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, born, withKennitala: false);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter);
        (await NominationTestApi.PostAsync(_admin, meet, lifter, "open", weightCategoryId)).EnsureSuccessStatusCode();
        await NominationTestApi.MoveMeetAsync(_admin, meet, 13);
        RegisteredLifter before = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single();

        // Act
        HttpResponseMessage response = await KennitalaTestApi.PutAsync(clubAdmin.Client, lifter, KennitalaTestApi.KennitalaFor(born));

        // Assert
        before.Marks.KennitalaMissing.ShouldBeTrue();
        before.CanChange.ShouldBeFalse();
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        RegisteredLifter after = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single();
        after.Marks.KennitalaMissing.ShouldBeFalse();
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenChangedAgeCategoryIsNotOffered()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        int weightCategoryId = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single().WeightCategoryId;

        // Act
        HttpResponseMessage response = await NominationTestApi.PutAsync(clubAdmin.Client, meet, nominationId, "masters1", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsAgeCategoryNotOffered);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenChangedWeightCategoryIsNotOffered()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string man = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string woman = await CreateWomanAsync(clubId);
        int womensWeightCategoryId = await NominationTestApi.OfferedWeightCategoryIdAsync(clubAdmin.Client, meet, woman);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, man);

        // Act
        HttpResponseMessage response = await NominationTestApi.PutAsync(clubAdmin.Client, meet, nominationId, "open", womensWeightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsWeightCategoryNotOffered);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenAdminOfAnotherClubChanges()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        (_, ClaimTestUser otherClubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        int weightCategoryId = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single().WeightCategoryId;

        // Act
        HttpResponseMessage response = await NominationTestApi.PutAsync(otherClubAdmin.Client, meet, nominationId, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await NominationTestApi.GetNominationAsync(fixture, nominationId)).ChangedOn.ShouldBeNull();
    }

    [Fact]
    public async Task ReturnsNotFound_WhenChangedRegistrationIsWithdrawn()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        int weightCategoryId = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single().WeightCategoryId;
        (await NominationTestApi.DeleteAsync(clubAdmin.Client, meet, nominationId)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await NominationTestApi.PutAsync(clubAdmin.Client, meet, nominationId, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ReturnsNotFound_WhenChangedRegistrationBelongsToAnotherMeet()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string otherMeet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        int weightCategoryId = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single().WeightCategoryId;

        // Act
        HttpResponseMessage response = await NominationTestApi.PutAsync(clubAdmin.Client, otherMeet, nominationId, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenAdminOfAnotherClubReadsClubsRegistrations()
    {
        // Arrange
        (int clubId, _) = await CreateClubWithAdminAsync();
        (_, ClaimTestUser otherClubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string clubSlug = await ClubSlugOfAsync(lifter);

        // Act
        HttpResponseMessage response = await NominationTestApi.GetAsync(otherClubAdmin.Client, meet, clubSlug);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReturnsForbidden_WhenCallerIsNeitherClubAdminNorGlobalAdmin()
    {
        // Arrange
        (int clubId, _) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        ClaimTestUser user = await CreateUserAsync();

        // Act
        HttpResponseMessage get = await NominationTestApi.GetAsync(user.Client, meet);
        HttpResponseMessage post = await NominationTestApi.PostAsync(user.Client, meet, lifter, "open", 0);

        // Assert
        get.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        post.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadProblemTitleAsync(post)).ShouldBe(ErrorCodes.ClubAdminsForbidden);
    }

    [Fact]
    public async Task Page_ListsRegistrableThenLackingKennitalaThenRefused()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);
        string refused = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-40));
        string lacksKennitala = await NominationTestApi.CreateLifterAsync(_admin, clubId, withKennitala: false);
        string registrable = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Others.Select(l => l.AthleteSlug).ShouldBe([registrable, lacksKennitala, refused]);
        page.Others.Select(l => l.Status).ShouldBe([ClubLifterStatus.Registrable, ClubLifterStatus.LacksKennitala, ClubLifterStatus.Refused]);
        ClubLifter refusedLifter = page.Others[2];
        refusedLifter.Refusals.ShouldBe([ErrorCodes.NominationsMembershipTooShort]);
        refusedLifter.JoinedOn.ShouldBe(Today.AddDays(-40));
        refusedLifter.MemberRequiredFrom.ShouldBe(Today.AddDays(30).AddMonths(-3));
        refusedLifter.Options.ShouldBeEmpty();
        page.Window.ShouldBe(NominationWindow.Open);
    }

    [Fact]
    public async Task Page_ListsLifterUnderClubOnMeetDate()
    {
        // Arrange
        int formerClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, formerClubId);
        (await AthleteClaimTestApi.AddClubHistoryEntryAsync(_admin, lifter, clubId, Today.AddDays(10))).EnsureSuccessStatusCode();

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Others.ShouldContain(l => l.AthleteSlug == lifter);
    }

    [Fact]
    public async Task DeleteMeet_ReturnsConflict_WhileRegistrationIsActive()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);

        // Act
        HttpResponseMessage response = await _admin.DeleteAsync($"/meets/{meet}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.MeetsHasNominations);
    }

    [Fact]
    public async Task DeleteMeet_Succeeds_WhenRegistrationsAreWithdrawn()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        (await NominationTestApi.DeleteAsync(clubAdmin.Client, meet, nominationId)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _admin.DeleteAsync($"/meets/{meet}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task DeleteAthlete_ReturnsConflict_WhileRegistrationIsActive()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);

        // Act
        HttpResponseMessage response = await _admin.DeleteAsync($"/athletes/{lifter}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.AthletesHasNominations);
    }

    [Fact]
    public async Task DeleteAthlete_Succeeds_WhenRegistrationsAreWithdrawn()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int nominationId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        (await NominationTestApi.DeleteAsync(clubAdmin.Client, meet, nominationId)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await _admin.DeleteAsync($"/athletes/{lifter}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    // Under 24 in the year of a meet a month away, so both the junior and the open class are offered.
    private static DateOnly JuniorDateOfBirth() => new(Today.AddDays(30).Year - 21, 6, 1);

    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        return error?.Code;
    }

    private static async Task<string?> ReadProblemTitleAsync(HttpResponseMessage response)
    {
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken.None));
        return problem.RootElement.GetProperty("title").GetString();
    }

    private async Task<string> ClubSlugOfAsync(string athleteSlug)
    {
        AthleteDetails? details = await _admin.GetFromJsonAsync<AthleteDetails>($"/athletes/{athleteSlug}", CancellationToken.None);
        return details!.ClubSlug!;
    }

    private async Task<string> CreateWomanAsync(int clubId)
    {
        DateOnly born = NominationTestApi.AdultDateOfBirth();
        CreateAthleteCommand command = new Builders.CreateAthleteCommandBuilder()
            .WithGender("f")
            .WithDateOfBirth(born)
            .WithClubId(clubId)
            .WithClubStartDate(Today.AddYears(-1))
            .Build();
        (await _admin.PostAsJsonAsync("/athletes", command, CancellationToken.None)).EnsureSuccessStatusCode();
        List<AthleteSummary>? athletes = await _admin.GetFromJsonAsync<List<AthleteSummary>>("/athletes", CancellationToken.None);
        string slug = athletes!.First(a => a.Name == $"{command.FirstName} {command.LastName}").Slug!;
        await KennitalaTestApi.SaveAsync(_admin, slug, KennitalaTestApi.KennitalaFor(born));
        return slug;
    }

    private async Task<(int ClubId, ClaimTestUser ClubAdmin)> CreateClubWithAdminAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser clubAdmin = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);
        return (clubId, clubAdmin);
    }

    private async Task<ClaimTestUser> CreateUserAsync()
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(user);
        return user;
    }
}
