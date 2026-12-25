using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

// A lifter asks their club to register them; the request becomes the registration (DOMAIN.md § Registration).
[Collection(nameof(NominationsCollection))]
public sealed class NominationRequestTests(CollectionFixture fixture) : IAsyncDisposable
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
    public async Task Request_IsListedForTheClub_AndCountsNowhere()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);

        // Assert
        MeetNominations page = await NominationTestApi.ReadAsync(club.Admin.Client, meet);
        NominationRequest request = page.Requests.ShouldHaveSingleItem();
        request.NominationId.ShouldBe(nominationId);
        request.AthleteSlug.ShouldBe(athlete);
        request.RequestedOn.ShouldBe(Today);
        request.AgeCategorySlug.ShouldBe("open");
        page.Registered.ShouldBeEmpty();
        page.Others.ShouldNotContain(o => o.AthleteSlug == athlete);
        (await NominationTestApi.ReadAllAsync(_admin, meet)).Registered.ShouldBeEmpty();
        (await ReadPanelAsync(club.Admin.Client, club.Slug)).UpcomingMeets.Single(m => m.Slug == meet).RegisteredCount.ShouldBe(0);
    }

    [Fact]
    public async Task Request_WithoutLinkedAthlete_IsForbidden()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        HttpResponseMessage response = await PostRequestAsync(user.Client, meet, "open", 1);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Request_Twice_IsAlreadyRegistered()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await RequestAsync(lifter.Client, meet, athlete);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, athlete);

        // Act
        HttpResponseMessage response = await PostRequestAsync(lifter.Client, meet, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsAlreadyRegistered);
    }

    [Fact]
    public async Task Request_WithoutClubOnMeetDate_IsNoClub()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId);
        await fixture.ExecuteSqlAsync($"DELETE FROM ClubHistory WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {athlete})");
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        HttpResponseMessage response = await PostRequestAsync(lifter.Client, meet, "open", 1);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsNoClub);
    }

    [Fact]
    public async Task Request_WhenMembershipTooShort_IsRefused()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, _) = await CreateLinkedLifterAsync(clubId, clubStartDate: Today.AddDays(-5));
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);

        // Act
        HttpResponseMessage response = await PostRequestAsync(lifter.Client, meet, "open", 1);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsMembershipTooShort);
    }

    [Fact]
    public async Task Request_BeforeRegistrationOpens_IsRegistrationNotOpen()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 60, opensInDays: 5);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, athlete);

        // Act
        HttpResponseMessage response = await PostRequestAsync(lifter.Client, meet, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsRegistrationNotOpen);
    }

    [Fact]
    public async Task Request_WithoutKennitala_IsKennitalaMissing()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId, withKennitala: false);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, athlete);

        // Act
        HttpResponseMessage response = await PostRequestAsync(lifter.Client, meet, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsKennitalaMissing);
    }

    [Fact]
    public async Task Request_WithKennitala_SavesItFirst()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        DateOnly born = NominationTestApi.AdultDateOfBirth();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId, withKennitala: false, dateOfBirth: born);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, athlete);

        // Act
        HttpResponseMessage response = await lifter.Client.PostAsJsonAsync(
            $"/meets/{meet}/nominations/requests",
            new RequestNominationCommand("open", weightCategoryId, KennitalaTestApi.KennitalaFor(born)),
            CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await NominationTestApi.CheckAsync(_admin, meet, athlete)).Refusals.ShouldNotContain(ErrorCodes.NominationsKennitalaMissing);
    }

    [Fact]
    public async Task ClubAdmin_Approves_RequestBecomesTheRegistration()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        NominationRequest request = (await NominationTestApi.ReadAsync(club.Admin.Client, meet)).Requests.Single();
        int otherClass = request.Options.Single(o => o.Slug == "open").WeightCategories[1].WeightCategoryId;

        // Act
        HttpResponseMessage response = await ApproveAsync(club.Admin.Client, meet, nominationId, otherClass, request.WeightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Nomination stored = await NominationTestApi.GetNominationAsync(fixture, nominationId);
        stored.IsActive.ShouldBeTrue();
        stored.WeightCategoryId.ShouldBe(otherClass);
        stored.RequestedBy.ShouldBe(lifter.Command.UserName);
        stored.ApprovedBy.ShouldBe(club.Admin.Command.UserName);
        stored.RegisteredBy.ShouldBe(club.Admin.Command.UserName);
        stored.ApprovedOn.ShouldNotBeNull();
        MeetNominations page = await NominationTestApi.ReadAsync(club.Admin.Client, meet);
        page.Requests.ShouldBeEmpty();
        page.Registered.ShouldHaveSingleItem().NominationId.ShouldBe(nominationId);
    }

    [Fact]
    public async Task GlobalAdmin_Approves()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        NominationRequest request = (await NominationTestApi.ReadAllAsync(_admin, meet)).Requests.Single(r => r.NominationId == nominationId);

        // Act
        HttpResponseMessage response = await ApproveAsync(_admin, meet, nominationId, request.WeightCategoryId, request.WeightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await NominationTestApi.ReadAllAsync(_admin, meet)).Registered.ShouldContain(r => r.NominationId == nominationId);
    }

    [Fact]
    public async Task AdminOfAnotherClub_CannotApprove()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        Club other = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);

        // Act
        HttpResponseMessage response = await ApproveAsync(other.Admin.Client, meet, nominationId, 1, 1);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Approve_AnsweredRequest_IsRequestNotWaiting()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        (await DeclineAsync(club.Admin.Client, meet, nominationId, null)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await ApproveAsync(club.Admin.Client, meet, nominationId, 1, 1);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsRequestNotWaiting);
    }

    [Fact]
    public async Task Approve_OnTheDeadlineDay_Succeeds()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        int weightCategoryId = (await NominationTestApi.GetNominationAsync(fixture, nominationId)).WeightCategoryId;
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: RegistrationDeadlines.RegistrationClosesDaysBefore);

        // Act
        HttpResponseMessage response = await ApproveAsync(club.Admin.Client, meet, nominationId, weightCategoryId, weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Approve_TheDayAfterTheDeadline_IsRegistrationClosed_AndTheLifterSeesItLapsed()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        int weightCategoryId = (await NominationTestApi.GetNominationAsync(fixture, nominationId)).WeightCategoryId;
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: RegistrationDeadlines.RegistrationClosesDaysBefore - 1);

        // Act
        HttpResponseMessage response = await ApproveAsync(club.Admin.Client, meet, nominationId, weightCategoryId, weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsRegistrationClosed);
        MyRegistration mine = (await ReadMineAsync(lifter.Client)).Single(r => r.MeetSlug == meet);
        mine.Status.ShouldBe(MyRegistrationStatus.Lapsed);
        mine.AnswerBy.ShouldBe(Today.AddDays(-1));
        (await NominationTestApi.ReadAsync(club.Admin.Client, meet)).Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Decline_WithReason_TheLifterSeesIt_AndMayAskAgain()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);

        // Act
        HttpResponseMessage response = await DeclineAsync(club.Admin.Client, meet, nominationId, "  Of seint  ");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MyRegistration mine = (await ReadMineAsync(lifter.Client)).Single(r => r.MeetSlug == meet);
        mine.Status.ShouldBe(MyRegistrationStatus.Declined);
        mine.DeclineReason.ShouldBe("Of seint");
        (await ReadRequestableAsync(lifter.Client)).ShouldContain(m => m.MeetSlug == meet);
        (await RequestAsync(lifter.Client, meet, athlete)).ShouldNotBe(nominationId);
    }

    [Fact]
    public async Task Decline_WithTooLongReason_IsBadRequest()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);

        // Act
        HttpResponseMessage response = await DeclineAsync(club.Admin.Client, meet, nominationId, new string('x', Nomination.DeclineReasonMaxLength + 1));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsDeclineReasonTooLong);
    }

    [Fact]
    public async Task Lifter_WithdrawsRequest_ItShowsAsNeverMade()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);

        // Act
        HttpResponseMessage response = await lifter.Client.DeleteAsync($"/meets/{meet}/nominations/requests/{nominationId}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadMineAsync(lifter.Client)).ShouldNotContain(r => r.MeetSlug == meet);
        (await ReadRequestableAsync(lifter.Client)).ShouldContain(m => m.MeetSlug == meet);
        (await NominationTestApi.ReadAsync(club.Admin.Client, meet)).Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnotherUser_CannotWithdrawTheRequest()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId);
        ClaimTestUser other = await CreateUserAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);

        // Act
        HttpResponseMessage response = await other.Client.DeleteAsync($"/meets/{meet}/nominations/requests/{nominationId}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Lifter_ChangesWaitingRequest_ItKeepsWaitingWithTheNewClass()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        int otherClass = await OtherOpenWeightCategoryIdAsync(meet, athlete);

        // Act
        HttpResponseMessage response = await ChangeRequestAsync(lifter.Client, meet, nominationId, "open", otherClass);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Nomination stored = await NominationTestApi.GetNominationAsync(fixture, nominationId);
        stored.IsUnansweredRequest.ShouldBeTrue();
        stored.WeightCategoryId.ShouldBe(otherClass);
        stored.ChangedBy.ShouldBe(lifter.Command.UserName);
        stored.RequestedOn.ShouldNotBeNull();
        (await NominationTestApi.ReadAsync(club.Admin.Client, meet)).Requests.ShouldHaveSingleItem().WeightCategoryId.ShouldBe(otherClass);
    }

    [Fact]
    public async Task Mine_GivesAWaitingRequestItsClassesAndTheClassesToChangeTo()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);

        // Act
        MyRegistration mine = (await ReadMineAsync(lifter.Client)).Single(r => r.MeetSlug == meet);

        // Assert
        mine.AgeCategorySlug.ShouldBe("open");
        mine.WeightCategoryId.ShouldBe((await NominationTestApi.GetNominationAsync(fixture, nominationId)).WeightCategoryId);
        mine.Options.ShouldContain(o => o.Slug == "open" && o.WeightCategories.Any(w => w.WeightCategoryId == mine.WeightCategoryId));
    }

    [Fact]
    public async Task Mine_GivesARegistrationNoClassesToChangeTo()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        int weightCategoryId = (await NominationTestApi.GetNominationAsync(fixture, nominationId)).WeightCategoryId;
        (await ApproveAsync(club.Admin.Client, meet, nominationId, weightCategoryId, weightCategoryId)).EnsureSuccessStatusCode();

        // Act
        MyRegistration mine = (await ReadMineAsync(lifter.Client)).Single(r => r.MeetSlug == meet);

        // Assert
        mine.Status.ShouldBe(MyRegistrationStatus.Registered);
        mine.WeightCategoryId.ShouldBe(weightCategoryId);
        mine.Options.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnotherUser_CannotChangeTheRequest()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId);
        ClaimTestUser other = await CreateUserAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        int otherClass = await OtherOpenWeightCategoryIdAsync(meet, athlete);

        // Act
        HttpResponseMessage response = await ChangeRequestAsync(other.Client, meet, nominationId, "open", otherClass);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsNotFound);
    }

    [Fact]
    public async Task ChangeRequest_AnsweredRequest_IsRequestNotWaiting()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        int weightCategoryId = (await NominationTestApi.GetNominationAsync(fixture, nominationId)).WeightCategoryId;
        int otherClass = await OtherOpenWeightCategoryIdAsync(meet, athlete);
        (await ApproveAsync(club.Admin.Client, meet, nominationId, weightCategoryId, weightCategoryId)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await ChangeRequestAsync(lifter.Client, meet, nominationId, "open", otherClass);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsRequestNotWaiting);
        (await NominationTestApi.GetNominationAsync(fixture, nominationId)).WeightCategoryId.ShouldBe(weightCategoryId);
    }

    [Fact]
    public async Task ChangeRequest_TheDayAfterTheDeadline_IsRegistrationClosed()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        int otherClass = await OtherOpenWeightCategoryIdAsync(meet, athlete);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: RegistrationDeadlines.RegistrationClosesDaysBefore - 1);

        // Act
        HttpResponseMessage response = await ChangeRequestAsync(lifter.Client, meet, nominationId, "open", otherClass);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsRegistrationClosed);
    }

    [Fact]
    public async Task ChangeRequest_ToAnAgeCategoryNotOffered_IsBadRequest()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        int weightCategoryId = (await NominationTestApi.GetNominationAsync(fixture, nominationId)).WeightCategoryId;

        // Act
        HttpResponseMessage response = await ChangeRequestAsync(lifter.Client, meet, nominationId, "masters1", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsAgeCategoryNotOffered);
    }

    [Fact]
    public async Task ChangeRequest_ToAWeightClassNotOffered_IsBadRequest()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);

        // Act
        HttpResponseMessage response = await ChangeRequestAsync(lifter.Client, meet, nominationId, "open", int.MaxValue);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsWeightCategoryNotOffered);
    }

    [Fact]
    public async Task Approve_AfterTheLifterChangedTheRequest_IsRequestChanged_AndItKeepsWaiting()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        NominationRequest seen = (await NominationTestApi.ReadAsync(club.Admin.Client, meet)).Requests.Single();
        int otherClass = await OtherOpenWeightCategoryIdAsync(meet, athlete);
        (await ChangeRequestAsync(lifter.Client, meet, nominationId, "open", otherClass)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await ApproveAsync(club.Admin.Client, meet, nominationId, seen.WeightCategoryId, seen.WeightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(response)).ShouldBe(ErrorCodes.NominationsRequestChanged);
        Nomination stored = await NominationTestApi.GetNominationAsync(fixture, nominationId);
        stored.IsUnansweredRequest.ShouldBeTrue();
        stored.WeightCategoryId.ShouldBe(otherClass);
    }

    [Fact]
    public async Task Approve_AfterTheLifterChangedBackToTheClassesSeen_Succeeds()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        NominationRequest seen = (await NominationTestApi.ReadAsync(club.Admin.Client, meet)).Requests.Single();
        int otherClass = await OtherOpenWeightCategoryIdAsync(meet, athlete);
        (await ChangeRequestAsync(lifter.Client, meet, nominationId, "open", otherClass)).EnsureSuccessStatusCode();
        (await ChangeRequestAsync(lifter.Client, meet, nominationId, "open", seen.WeightCategoryId)).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await ApproveAsync(club.Admin.Client, meet, nominationId, otherClass, seen.WeightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await NominationTestApi.GetNominationAsync(fixture, nominationId)).WeightCategoryId.ShouldBe(otherClass);
    }

    [Fact]
    public async Task ClubRegistersDirectly_TheWaitingRequestBecomesTheRegistration()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        int weightCategoryId = (await NominationTestApi.GetNominationAsync(fixture, nominationId)).WeightCategoryId;

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(club.Admin.Client, meet, athlete, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await response.Content.ReadFromJsonAsync<CreatedNomination>(CancellationToken.None))!.NominationId.ShouldBe(nominationId);
        Nomination stored = await NominationTestApi.GetNominationAsync(fixture, nominationId);
        stored.IsActive.ShouldBeTrue();
        stored.RequestedBy.ShouldBe(lifter.Command.UserName);
    }

    [Fact]
    public async Task GlobalAdminRegistersLate_TheLapsedRequestBecomesTheRegistration()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        int weightCategoryId = (await NominationTestApi.GetNominationAsync(fixture, nominationId)).WeightCategoryId;
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 10);

        // Act
        HttpResponseMessage response = await NominationTestApi.PostAsync(_admin, meet, athlete, "open", weightCategoryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        Nomination stored = await NominationTestApi.GetNominationAsync(fixture, nominationId);
        stored.IsActive.ShouldBeTrue();
        stored.RegisteredAfterDeadline.ShouldBeTrue();
        stored.RequestedBy.ShouldBe(lifter.Command.UserName);
    }

    [Fact]
    public async Task AdminPanel_CountsWaitingRequests_AndListsThoseMeetsFirst()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string earlier = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 25);
        string later = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 50);
        await RequestAsync(lifter.Client, later, athlete);

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(club.Admin.Client, club.Slug);

        // Assert
        panel.UpcomingMeets.Single(m => m.Slug == later).WaitingRequestCount.ShouldBe(1);
        panel.UpcomingMeets.Single(m => m.Slug == earlier).WaitingRequestCount.ShouldBe(0);
        panel.UpcomingMeets[0].Slug.ShouldBe(later);
    }

    [Fact]
    public async Task WaitingOnKraft_ListsRequestsOfClubsWithoutAdmin()
    {
        // Arrange
        int clubWithoutAdmin = await ClubAdminTestApi.CreateClubAsync(_admin);
        Club clubWithAdmin = await CreateClubWithAdminAsync();
        (ClaimTestUser first, string firstAthlete) = await CreateLinkedLifterAsync(clubWithoutAdmin);
        (ClaimTestUser second, string secondAthlete) = await CreateLinkedLifterAsync(clubWithAdmin.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int waitingOnKraft = await RequestAsync(first.Client, meet, firstAthlete);
        int waitingOnClub = await RequestAsync(second.Client, meet, secondAthlete);

        // Act
        List<WaitingNominationRequest>? waiting = await _admin.GetFromJsonAsync<List<WaitingNominationRequest>>(
            "/nomination-requests/waiting-on-kraft",
            CancellationToken.None);

        // Assert
        WaitingNominationRequest row = waiting!.Single(w => w.NominationId == waitingOnKraft);
        row.MeetSlug.ShouldBe(meet);
        row.AgeCategory.ShouldBe("Opinn flokkur");
        row.AnswerBy.ShouldBe(Today.AddDays(30 - RegistrationDeadlines.RegistrationClosesDaysBefore));
        waiting!.ShouldNotContain(w => w.NominationId == waitingOnClub);
    }

    [Fact]
    public async Task AdminPanel_ListsTheClubsWaitingRequests_EarliestAnswerDeadlineFirst()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        DateOnly born = NominationTestApi.AdultDateOfBirth();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId, dateOfBirth: born);
        string later = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 50);
        string earlier = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 25);
        int laterRequest = await RequestAsync(lifter.Client, later, athlete);
        int earlierRequest = await RequestAsync(lifter.Client, earlier, athlete);

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(club.Admin.Client, club.Slug);

        // Assert
        panel.WaitingRequests.Select(r => r.NominationId).ShouldBe([earlierRequest, laterRequest]);
        WaitingNominationRequest first = panel.WaitingRequests[0];
        first.MeetSlug.ShouldBe(earlier);
        first.AthleteSlug.ShouldBe(athlete);
        first.BirthYear.ShouldBe(born.Year);
        first.AgeCategorySlug.ShouldBe("open");
        first.WeightCategoryId.ShouldBe((await NominationTestApi.GetNominationAsync(fixture, earlierRequest)).WeightCategoryId);
        first.Options.ShouldContain(o => o.Slug == "open" && o.WeightCategories.Any(w => w.WeightCategoryId == first.WeightCategoryId));
        first.AnswerBy.ShouldBe(Today.AddDays(25 - RegistrationDeadlines.RegistrationClosesDaysBefore));
    }

    [Fact]
    public async Task AdminPanel_LeavesOutRequestsOfAnotherClubsLifters()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        Club otherClub = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(otherClub.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await RequestAsync(lifter.Client, meet, athlete);

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(club.Admin.Client, club.Slug);

        // Assert
        panel.WaitingRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task AdminPanel_LeavesOutLapsedRequests()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await RequestAsync(lifter.Client, meet, athlete);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: RegistrationDeadlines.RegistrationClosesDaysBefore - 1);

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(club.Admin.Client, club.Slug);

        // Assert
        panel.WaitingRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task AdminPanel_AnsweredRequest_LeavesTheList()
    {
        // Arrange
        Club club = await CreateClubWithAdminAsync();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(club.ClubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);
        (await DeclineAsync(club.Admin.Client, meet, nominationId, reason: null)).EnsureSuccessStatusCode();

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(club.Admin.Client, club.Slug);

        // Assert
        panel.WaitingRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task WaitingOnKraft_ListsEarliestAnswerDeadlineFirst()
    {
        // Arrange
        int clubWithoutAdmin = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser first, string firstAthlete) = await CreateLinkedLifterAsync(clubWithoutAdmin);
        (ClaimTestUser second, string secondAthlete) = await CreateLinkedLifterAsync(clubWithoutAdmin);
        string later = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 50);
        string earlier = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 25);
        int laterRequest = await RequestAsync(first.Client, later, firstAthlete);
        int earlierRequest = await RequestAsync(second.Client, earlier, secondAthlete);

        // Act
        List<WaitingNominationRequest> waiting = await ReadWaitingOnKraftAsync();

        // Assert
        waiting
            .Where(w => w.NominationId == laterRequest || w.NominationId == earlierRequest)
            .Select(w => w.NominationId)
            .ShouldBe([earlierRequest, laterRequest]);
    }

    [Fact]
    public async Task WaitingOnKraft_GivesBirthYearAndClassOptions()
    {
        // Arrange
        int clubWithoutAdmin = await ClubAdminTestApi.CreateClubAsync(_admin);
        DateOnly born = NominationTestApi.AdultDateOfBirth();
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubWithoutAdmin, dateOfBirth: born);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RequestAsync(lifter.Client, meet, athlete);

        // Act
        List<WaitingNominationRequest> waiting = await ReadWaitingOnKraftAsync();

        // Assert
        WaitingNominationRequest row = waiting.Single(w => w.NominationId == nominationId);
        row.BirthYear.ShouldBe(born.Year);
        row.AgeCategorySlug.ShouldBe("open");
        row.WeightCategoryId.ShouldBe((await NominationTestApi.GetNominationAsync(fixture, nominationId)).WeightCategoryId);
        row.Options.ShouldContain(o => o.Slug == "open" && o.WeightCategories.Any(w => w.WeightCategoryId == row.WeightCategoryId));
    }

    [Fact]
    public async Task Requestable_ListsOpenMeetWithClasses()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, _) = await CreateLinkedLifterAsync(clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        IReadOnlyList<RequestableMeet> meets = await ReadRequestableAsync(lifter.Client);

        // Assert
        RequestableMeet row = meets.Single(m => m.MeetSlug == meet);
        row.Refusals.ShouldBeEmpty();
        row.HasKennitala.ShouldBeTrue();
        row.ClubTitle.ShouldNotBeNull();
        row.Options.ShouldContain(o => o.Slug == "open");
        row.AnswerBy.ShouldBe(Today.AddDays(30 - RegistrationDeadlines.RegistrationClosesDaysBefore));
    }

    [Fact]
    public async Task Requestable_GivesTheReason_WhenTheLifterCannotCompete()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, _) = await CreateLinkedLifterAsync(clubId, clubStartDate: Today.AddDays(-5));
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);

        // Act
        IReadOnlyList<RequestableMeet> meets = await ReadRequestableAsync(lifter.Client);

        // Assert
        RequestableMeet row = meets.Single(m => m.MeetSlug == meet);
        row.Refusals.ShouldBe([ErrorCodes.NominationsMembershipTooShort]);
        row.Options.ShouldBeEmpty();
    }

    [Fact]
    public async Task Requestable_LeavesOutMeetsWithAWaitingRequest()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        (ClaimTestUser lifter, string athlete) = await CreateLinkedLifterAsync(clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await RequestAsync(lifter.Client, meet, athlete);

        // Act
        IReadOnlyList<RequestableMeet> meets = await ReadRequestableAsync(lifter.Client);

        // Assert
        meets.ShouldNotContain(m => m.MeetSlug == meet);
        MyRegistration mine = (await ReadMineAsync(lifter.Client)).Single(r => r.MeetSlug == meet);
        mine.Status.ShouldBe(MyRegistrationStatus.Waiting);
        mine.AgeCategory.ShouldBe("Opinn flokkur");
    }

    private static Task<HttpResponseMessage> PostRequestAsync(HttpClient client, string meet, string ageCategorySlug, int weightCategoryId) =>
        client.PostAsJsonAsync(
            $"/meets/{meet}/nominations/requests",
            new RequestNominationCommand(ageCategorySlug, weightCategoryId),
            CancellationToken.None);

    // The requested class is the lifter's choice as the approving admin saw it.
    private static Task<HttpResponseMessage> ApproveAsync(HttpClient client, string meet, int nominationId, int weightCategoryId, int requestedWeightCategoryId) =>
        client.PostAsJsonAsync(
            $"/meets/{meet}/nominations/{nominationId}/approval",
            new ApproveNominationRequestCommand("open", weightCategoryId, "open", requestedWeightCategoryId),
            CancellationToken.None);

    private static Task<HttpResponseMessage> ChangeRequestAsync(HttpClient client, string meet, int nominationId, string ageCategorySlug, int weightCategoryId) =>
        client.PutAsJsonAsync(
            $"/meets/{meet}/nominations/requests/{nominationId}",
            new ChangeNominationRequestCommand(ageCategorySlug, weightCategoryId),
            CancellationToken.None);

    private static Task<HttpResponseMessage> DeclineAsync(HttpClient client, string meet, int nominationId, string? reason) =>
        client.PostAsJsonAsync(
            $"/meets/{meet}/nominations/{nominationId}/decline",
            new DeclineNominationRequestCommand(reason),
            CancellationToken.None);

    private static async Task<IReadOnlyList<MyRegistration>> ReadMineAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<MyRegistration>>("/users/me/nominations", CancellationToken.None))!;

    private static async Task<IReadOnlyList<RequestableMeet>> ReadRequestableAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<RequestableMeet>>("/users/me/nominations/requestable", CancellationToken.None))!;

    private static async Task<ClubAdminPanel> ReadPanelAsync(HttpClient client, string clubSlug) =>
        (await client.GetFromJsonAsync<ClubAdminPanel>($"/teams/{clubSlug}/admin-panel", CancellationToken.None))!;

    private async Task<List<WaitingNominationRequest>> ReadWaitingOnKraftAsync() =>
        (await _admin.GetFromJsonAsync<List<WaitingNominationRequest>>("/nomination-requests/waiting-on-kraft", CancellationToken.None))!;

    // An offered class of the open age category other than the one RequestAsync asks for.
    private async Task<int> OtherOpenWeightCategoryIdAsync(string meet, string athlete) =>
        (await NominationTestApi.CheckAsync(_admin, meet, athlete)).Options.Single(o => o.Slug == "open").WeightCategories[1].WeightCategoryId;

    private async Task<int> RequestAsync(HttpClient client, string meet, string athlete)
    {
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, athlete);
        HttpResponseMessage response = await PostRequestAsync(client, meet, "open", weightCategoryId);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<CreatedNomination>(CancellationToken.None))!.NominationId;
    }

    private async Task<(ClaimTestUser User, string Athlete)> CreateLinkedLifterAsync(
        int clubId,
        DateOnly? clubStartDate = null,
        bool withKennitala = true,
        DateOnly? dateOfBirth = null)
    {
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, clubId, dateOfBirth, clubStartDate, withKennitala);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, athlete);
        return (user, athlete);
    }

    private async Task<ClaimTestUser> CreateUserAsync()
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(user);
        return user;
    }

    private async Task<Club> CreateClubWithAdminAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser clubAdmin = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);

        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        string clubSlug = await dbContext.Set<KRAFT.Results.WebApi.Features.Clubs.Club>()
            .Where(c => c.ClubId == clubId)
            .Select(c => c.Slug)
            .SingleAsync(CancellationToken.None);

        return new Club(clubId, clubSlug, clubAdmin);
    }

    private sealed record class Club(int ClubId, string Slug, ClaimTestUser Admin);
}
