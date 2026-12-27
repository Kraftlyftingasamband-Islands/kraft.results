using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

[Collection(nameof(NominationsCollection))]
public sealed class RegisteredLiftersTests(CollectionFixture fixture) : IAsyncDisposable
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _visitor = fixture.Factory!.CreateClient();
    private readonly List<ClaimTestUser> _users = [];

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _visitor.Dispose();

        foreach (ClaimTestUser user in _users)
        {
            user.Client.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task HidesRegistrationsAndParticipations_OnDayRegistrationCloses()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 21);
        string registered = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string weighedIn = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, registered);
        await AddParticipantAsync(meet, weighedIn);

        // Act
        List<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(_visitor, meet);

        // Assert
        lifters.ShouldBeEmpty();
        (await _visitor.GetFromJsonAsync<List<MeetParticipation>>($"/meets/{meet}/participations", CancellationToken.None)).ShouldBeEmpty();
        MeetDetails details = await ReadDetailsAsync(meet);
        details.IsRegistrationOpen.ShouldBeTrue();
        details.ShowsRegistrations.ShouldBeFalse();
        MeetSummary summary = await ReadSummaryAsync(meet);
        summary.IsRegistrationOpen.ShouldBeTrue();
        summary.ParticipantCount.ShouldBe(0);
    }

    [Theory]
    [InlineData(30, 1, false)]
    [InlineData(30, 0, true)]
    [InlineData(21, -1, true)]
    [InlineData(20, -1, false)]
    public async Task IsRegistrationOpen_FromOpeningDayThroughDayRegistrationCloses(int startsInDays, int opensInDays, bool expected)
    {
        // Arrange
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays, opensInDays);

        // Act
        MeetDetails details = await ReadDetailsAsync(meet);

        // Assert
        details.IsRegistrationOpen.ShouldBe(expected);
        (await ReadSummaryAsync(meet)).IsRegistrationOpen.ShouldBe(expected);
    }

    [Fact]
    public async Task AdminStillReadsParticipations_WhileRegistrationIsOpen()
    {
        // Arrange
        (int clubId, _) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string weighedIn = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await AddParticipantAsync(meet, weighedIn);

        // Act
        List<MeetParticipation>? participations = await _admin.GetFromJsonAsync<List<MeetParticipation>>($"/meets/{meet}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull().ShouldHaveSingleItem().AthleteSlug.ShouldBe(weighedIn);
    }

    [Fact]
    public async Task GlobalAdminReadsRegistrationsAndParticipationsOnce_WhileRegistrationIsOpen()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string registeredOnly = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string registeredAndWeighedIn = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string weighedInOnly = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, registeredOnly);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, registeredAndWeighedIn);
        await AddParticipantAsync(meet, registeredAndWeighedIn);
        await AddParticipantAsync(meet, weighedInOnly);

        // Act
        List<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(_admin, meet);

        // Assert
        lifters.Select(l => l.AthleteSlug).Order().ShouldBe(new[] { registeredOnly, registeredAndWeighedIn, weighedInOnly }.Order());
        MeetDetails details = (await _admin.GetFromJsonAsync<MeetDetails>($"/meets/{meet}", CancellationToken.None))!;
        details.IsRegistrationOpen.ShouldBeTrue();
        details.ShowsRegistrations.ShouldBeFalse();
        List<MeetSummary>? meets = await _admin.GetFromJsonAsync<List<MeetSummary>>($"/meets?year={details.StartDate.Year}", CancellationToken.None);
        MeetSummary summary = meets!.Single(m => m.Slug == meet);
        summary.IsRegistrationOpen.ShouldBeTrue();
        summary.ShowsRegistrations.ShouldBeFalse();
        summary.ParticipantCount.ShouldBe(0);
    }

    [Fact]
    public async Task AnswersEmptyToVisitorAndClubAdmin_WhileRegistrationIsOpen()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string registered = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string weighedIn = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, registered);
        await AddParticipantAsync(meet, weighedIn);

        // Act
        List<MeetRegisteredLifter> visitorLifters = await ReadRegisteredLiftersAsync(_visitor, meet);
        List<MeetRegisteredLifter> clubAdminLifters = await ReadRegisteredLiftersAsync(clubAdmin.Client, meet);

        // Assert
        visitorLifters.ShouldBeEmpty();
        clubAdminLifters.ShouldBeEmpty();
    }

    [Fact]
    public async Task GlobalAdminListLeavesOutWaitingAndDeclinedRequests_WhileRegistrationIsOpen()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string registered = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, registered);
        string waiting = await RequestRegistrationAsync(clubId, meet);
        string declined = await RequestRegistrationAsync(clubId, meet);
        int declinedId = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Requests.Single(r => r.AthleteSlug == declined).NominationId;
        (await clubAdmin.Client.PostAsJsonAsync(
            $"/meets/{meet}/nominations/{declinedId}/decline",
            new DeclineNominationRequestCommand(null),
            CancellationToken.None)).EnsureSuccessStatusCode();

        // Act
        List<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(_admin, meet);

        // Assert
        lifters.ShouldHaveSingleItem().AthleteSlug.ShouldBe(registered);
        lifters.ShouldNotContain(l => l.AthleteSlug == waiting);
    }

    [Fact]
    public async Task GlobalAdminListLeavesOutWithdrawnRegistration_WhileRegistrationIsOpen()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string kept = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string withdrawn = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, kept);
        int withdrawnId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, withdrawn);
        (await NominationTestApi.DeleteAsync(clubAdmin.Client, meet, withdrawnId)).EnsureSuccessStatusCode();

        // Act
        List<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(_admin, meet);

        // Assert
        lifters.ShouldHaveSingleItem().AthleteSlug.ShouldBe(kept);
    }

    [Fact]
    public async Task ListsRegistrationWithClassAndClubOnMeetDate_DayAfterRegistrationCloses()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        int weightCategoryId = await NominationTestApi.OfferedWeightCategoryIdAsync(clubAdmin.Client, meet, lifter);
        (await NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", weightCategoryId)).EnsureSuccessStatusCode();
        string weightClass = (await NominationTestApi.ReadAsync(clubAdmin.Client, meet)).Registered.Single().WeightCategory;
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 20);

        // Act
        List<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(_visitor, meet);

        // Assert
        MeetRegisteredLifter shown = lifters.ShouldHaveSingleItem();
        shown.AthleteSlug.ShouldBe(lifter);
        shown.AgeCategorySlug.ShouldBe("open");
        shown.WeightCategory.ShouldBe(weightClass);
        shown.Club.ShouldBe(await ClubShortTitleOfAsync(lifter));
        MeetDetails details = await ReadDetailsAsync(meet);
        details.IsRegistrationOpen.ShouldBeFalse();
        details.ShowsRegistrations.ShouldBeTrue();
        MeetSummary summary = await ReadSummaryAsync(meet);
        summary.ShowsRegistrations.ShouldBeTrue();
        summary.ParticipantCount.ShouldBe(1);
    }

    [Fact]
    public async Task LeavesOutWithdrawnRegistration()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string kept = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string withdrawn = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, kept);
        int withdrawnId = await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, withdrawn);
        (await NominationTestApi.DeleteAsync(clubAdmin.Client, meet, withdrawnId)).EnsureSuccessStatusCode();
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 20);

        // Act
        List<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(_visitor, meet);

        // Assert
        lifters.ShouldHaveSingleItem().AthleteSlug.ShouldBe(kept);
        (await ReadSummaryAsync(meet)).ParticipantCount.ShouldBe(1);
    }

    [Fact]
    public async Task ListsRegistrationsAndParticipationsOnce_AfterMeetWithoutAttempts()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string registeredOnly = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string registeredAndWeighedIn = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string weighedInOnly = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, registeredOnly);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, registeredAndWeighedIn);
        await AddParticipantAsync(meet, registeredAndWeighedIn);
        await AddParticipantAsync(meet, weighedInOnly);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: -3);

        // Act
        List<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(_visitor, meet);

        // Assert
        lifters.Select(l => l.AthleteSlug).Order().ShouldBe(new[] { registeredOnly, registeredAndWeighedIn, weighedInOnly }.Order());
        MeetDetails details = await ReadDetailsAsync(meet);
        details.IsUpcoming.ShouldBeFalse();
        details.ShowsRegistrations.ShouldBeTrue();
        MeetSummary summary = await ReadSummaryAsync(meet);
        summary.ShowsRegistrations.ShouldBeTrue();
        summary.ParticipantCount.ShouldBe(3);
    }

    [Fact]
    public async Task ShowsParticipationsInsteadOfRegistrations_OnceAnAttemptIsRecorded()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string registeredOnly = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string lifting = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, registeredOnly);
        (int meetId, int participationId) = await AddParticipantAsync(meet, lifting);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: -3);

        // Act
        await RecordAttemptAsync(meetId, participationId);

        // Assert
        (await ReadRegisteredLiftersAsync(_visitor, meet)).ShouldBeEmpty();
        (await ReadDetailsAsync(meet)).ShowsRegistrations.ShouldBeFalse();
        MeetSummary summary = await ReadSummaryAsync(meet);
        summary.ShowsRegistrations.ShouldBeFalse();
        summary.ParticipantCount.ShouldBe(1);
    }

    [Fact]
    public async Task ShowsRegistrationsAgain_WhenEveryAttemptIsDeleted()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string registeredOnly = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string lifting = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, registeredOnly);
        (int meetId, int participationId) = await AddParticipantAsync(meet, lifting);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: -3);
        await RecordAttemptAsync(meetId, participationId);

        // Act
        (await _admin.DeleteAsync($"/meets/{meetId}/participants/{participationId}/attempts/{(int)Discipline.Squat}/1", CancellationToken.None)).EnsureSuccessStatusCode();

        // Assert
        (await ReadRegisteredLiftersAsync(_visitor, meet)).Count.ShouldBe(2);
        (await ReadSummaryAsync(meet)).ParticipantCount.ShouldBe(2);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(5, false)]
    [InlineData(null, true)]
    public async Task ListsParticipations_WhenMeetTakesNoRegistrationsOrHasNotOpened(int? opensInDays, bool isInternational)
    {
        // Arrange
        (int clubId, _) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: opensInDays, isInternational: isInternational);
        string weighedIn = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await AddParticipantAsync(meet, weighedIn);

        // Act
        List<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(_visitor, meet);

        // Assert
        lifters.ShouldHaveSingleItem().AthleteSlug.ShouldBe(weighedIn);
        (await _visitor.GetFromJsonAsync<List<MeetParticipation>>($"/meets/{meet}/participations", CancellationToken.None)).ShouldNotBeNull().Count.ShouldBe(1);
        MeetSummary summary = await ReadSummaryAsync(meet);
        summary.IsRegistrationOpen.ShouldBeFalse();
        summary.ShowsRegistrations.ShouldBeFalse();
        summary.ParticipantCount.ShouldBe(1);
    }

    [Fact]
    public async Task ListsRegistrationWithLogoOfClubOnMeetDate()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        await GiveClubLogoAsync(clubId, "registered-club.png");
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 20);

        // Act
        List<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(_visitor, meet);

        // Assert
        lifters.ShouldHaveSingleItem().ClubLogoImageFilename.ShouldBe("registered-club.png");
    }

    [Fact]
    public async Task ListsParticipationWithLogoOfItsClub()
    {
        // Arrange
        (int clubId, _) = await CreateClubWithAdminAsync();
        await GiveClubLogoAsync(clubId, "participating-club.png");
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: null);
        string weighedIn = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await AddParticipantAsync(meet, weighedIn);

        // Act
        List<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(_visitor, meet);

        // Assert
        lifters.ShouldHaveSingleItem().ClubLogoImageFilename.ShouldBe("participating-club.png");
    }

    [Fact]
    public async Task ListsNoLogo_WhenClubHasNone()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string registered = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string weighedIn = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, registered);
        await AddParticipantAsync(meet, weighedIn);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: 20);

        // Act
        List<MeetRegisteredLifter> lifters = await ReadRegisteredLiftersAsync(_visitor, meet);

        // Assert
        lifters.Count.ShouldBe(2);
        lifters.ShouldAllBe(l => l.ClubLogoImageFilename == null);
    }

    [Fact]
    public async Task ReturnsNotFound_WhenMeetDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await _visitor.GetAsync($"/meets/no-such-meet-{Guid.NewGuid():N}/registered-lifters", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static async Task<List<MeetRegisteredLifter>> ReadRegisteredLiftersAsync(HttpClient client, string meet)
    {
        HttpResponseMessage response = await client.GetAsync($"/meets/{meet}/registered-lifters", CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<List<MeetRegisteredLifter>>(CancellationToken.None))!;
    }

    private async Task<MeetDetails> ReadDetailsAsync(string meet) =>
        (await _visitor.GetFromJsonAsync<MeetDetails>($"/meets/{meet}", CancellationToken.None))!;

    private async Task<MeetSummary> ReadSummaryAsync(string meet)
    {
        MeetDetails details = await ReadDetailsAsync(meet);
        List<MeetSummary>? meets = await _visitor.GetFromJsonAsync<List<MeetSummary>>($"/meets?year={details.StartDate.Year}", CancellationToken.None);
        return meets!.Single(m => m.Slug == meet);
    }

    private async Task<(int MeetId, int ParticipationId)> AddParticipantAsync(string meet, string athleteSlug)
    {
        MeetDetails details = await ReadDetailsAsync(meet);
        HttpResponseMessage response = await _admin.PostAsJsonAsync(
            $"/meets/{details.MeetId}/participants",
            new AddParticipantCommand(athleteSlug, 80m, "open"),
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
        AddParticipantResponse? added = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        return (details.MeetId, added!.ParticipationId);
    }

    private async Task RecordAttemptAsync(int meetId, int participationId)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder().WithWeight(100m).WithGood(true).Build();
        HttpResponseMessage response = await _admin.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)Discipline.Squat}/1",
            command,
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    // No endpoint writes a club's logo; logos come from the legacy system.
    private Task GiveClubLogoAsync(int clubId, string logoFilename) =>
        fixture.ExecuteSqlAsync($"UPDATE Teams SET LogoImageFilename = {logoFilename} WHERE TeamId = {clubId}");

    private async Task<string?> ClubShortTitleOfAsync(string athleteSlug)
    {
        AthleteDetails? details = await _admin.GetFromJsonAsync<AthleteDetails>($"/athletes/{athleteSlug}", CancellationToken.None);
        return details!.ClubShortTitle;
    }

    // A lifter of the club, signed in and linked to their athlete, asks the club to register them.
    private async Task<string> RequestRegistrationAsync(int clubId, string meet)
    {
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        ClaimTestUser lifter = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(lifter);
        await AthleteClaimTestApi.LinkAsync(_admin, lifter, athlete);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, athlete);
        HttpResponseMessage response = await lifter.Client.PostAsJsonAsync(
            $"/meets/{meet}/nominations/requests",
            new RequestNominationCommand("open", weightCategoryId),
            CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return athlete;
    }

    private async Task<(int ClubId, ClaimTestUser ClubAdmin)> CreateClubWithAdminAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser clubAdmin = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(clubAdmin);
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);
        return (clubId, clubAdmin);
    }
}
