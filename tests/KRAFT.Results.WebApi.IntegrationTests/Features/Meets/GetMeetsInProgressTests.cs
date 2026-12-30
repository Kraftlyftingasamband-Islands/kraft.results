using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

// The front page's "Mót í vinnslu" (DOMAIN.md § Meets in progress). Other tests share the database, so each test
// reads only the meets it made.
[Collection(nameof(NominationsCollection))]
public sealed class GetMeetsInProgressTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/meets/in-progress";

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _operator = fixture.Factory!.CreateClient();
    private readonly HttpClient _anonymous = fixture.Factory!.CreateClient();
    private readonly List<HttpClient> _clients = [];
    private int _clubId;

    public enum Viewer
    {
        Admin,
        MeetOperator,
    }

    private static DateOnly Today => NominationTestApi.Today;

    public async ValueTask InitializeAsync()
    {
        await SignInAsync(_operator, TestSeedConstants.MeetOperatorUser.Username, TestSeedConstants.MeetOperatorUser.Password);
        _clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
    }

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _operator.Dispose();
        _anonymous.Dispose();

        foreach (HttpClient client in _clients)
        {
            client.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ReturnsUnauthorized_WithoutASignIn()
    {
        // Act
        HttpResponseMessage response = await _anonymous.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsForbidden_ToAUserWithoutEitherRole()
    {
        // Arrange
        HttpClient user = await CreateUserAsync([], clubId: _clubId);

        // Act
        HttpResponseMessage response = await user.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(Viewer.Admin)]
    [InlineData(Viewer.MeetOperator)]
    public async Task ListsADomesticMeetHeldToday_AsOngoing_WithItsPlatforms(Viewer viewer)
    {
        // Arrange
        (string slug, string title) = await CreateMeetWithTitleAsync(startsInDays: 0);
        await AddGroupAsync(slug, await AddPlatformAsync(slug));

        // Act
        MeetInProgress? meet = await FindAsync(Client(viewer), slug);

        // Assert
        meet.ShouldNotBeNull();
        meet.Title.ShouldBe(title);
        meet.StartDate.ShouldBe(Today);
        meet.EndDate.ShouldBeNull();
        meet.IsInternational.ShouldBeFalse();
        meet.Status.ShouldBe(MeetProgress.Ongoing);
        meet.Platforms.ShouldBe([1]);
        meet.ShowsRacks.ShouldBeTrue();
    }

    [Fact]
    public async Task ShowsNoRacks_ForADeadliftOnlyMeetHeldToday()
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: 0, meetTypeId: 3);

        // Act
        MeetInProgress? meet = await FindAsync(_operator, slug);

        // Assert
        meet.ShouldNotBeNull().ShowsRacks.ShouldBeFalse();
    }

    [Theory]
    [InlineData(Viewer.Admin, true)]
    [InlineData(Viewer.MeetOperator, false)]
    public async Task ListsAnInternationalMeetHeldToday_AsOngoing_ToAnAdminOnly(Viewer viewer, bool listed)
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: 0, international: true);

        // Act
        MeetInProgress? meet = await FindAsync(Client(viewer), slug);

        // Assert
        if (listed)
        {
            meet.ShouldNotBeNull();
            meet.Status.ShouldBe(MeetProgress.Ongoing);
            meet.IsInternational.ShouldBeTrue();
            meet.Platforms.ShouldBeEmpty();
            meet.ShowsRacks.ShouldBeFalse();
        }
        else
        {
            meet.ShouldBeNull();
        }
    }

    [Theory]
    [InlineData(Viewer.Admin, true)]
    [InlineData(Viewer.MeetOperator, false)]
    public async Task ListsAFinishedMeetWithALifterWithoutAnAttempt_AsResultsMissing_ToAnAdminOnly(Viewer viewer, bool listed)
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: -5);
        await WeighInAsync(slug, attempts: false);

        // Act
        MeetInProgress? meet = await FindAsync(Client(viewer), slug);

        // Assert
        (meet?.Status).ShouldBe(listed ? MeetProgress.ResultsMissing : null);
    }

    [Theory]
    [InlineData(Viewer.Admin, true)]
    [InlineData(Viewer.MeetOperator, false)]
    public async Task ListsAFinishedMeetWithEveryAttemptAndUnpublishedResults_AsResultsUnpublished_ToAnAdminOnly(Viewer viewer, bool listed)
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: -5, published: false);
        await WeighInAsync(slug, attempts: true);

        // Act
        MeetInProgress? meet = await FindAsync(Client(viewer), slug);

        // Assert
        (meet?.Status).ShouldBe(listed ? MeetProgress.ResultsUnpublished : null);
    }

    [Theory]
    [InlineData(Viewer.Admin)]
    [InlineData(Viewer.MeetOperator)]
    public async Task ListsADomesticMeetWhoseRegistrationClosed_AsRegistrationClosed(Viewer viewer)
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: 10, opensInDays: -40);

        // Act
        MeetInProgress? meet = await FindAsync(Client(viewer), slug);

        // Assert
        (meet?.Status).ShouldBe(MeetProgress.RegistrationClosed);
        meet!.Platforms.ShouldBeEmpty();
        meet.ShowsRacks.ShouldBeFalse();
    }

    [Theory]
    [InlineData(Viewer.Admin, true)]
    [InlineData(Viewer.MeetOperator, false)]
    public async Task ListsADomesticMeetOpenForRegistration_AsRegistrationOpen_ToAnAdminOnly(Viewer viewer, bool listed)
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: 30, opensInDays: -1);

        // Act
        MeetInProgress? meet = await FindAsync(Client(viewer), slug);

        // Assert
        (meet?.Status).ShouldBe(listed ? MeetProgress.RegistrationOpen : null);
    }

    [Fact]
    public async Task LeavesOut_AMeetWhoseOpeningDateIsStillAhead()
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: 60, opensInDays: 10);

        // Act
        MeetInProgress? meet = await FindAsync(_admin, slug);

        // Assert
        meet.ShouldBeNull();
    }

    [Fact]
    public async Task LeavesOut_ADomesticMeetNotStartedWithoutAnOpeningDate_EvenWithRegistrationsAndGroups()
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: 30, opensInDays: -1);
        await RegisterAsync(slug);
        await AddGroupAsync(slug, await AddPlatformAsync(slug));
        await UpdateMeetAsync(slug, startsInDays: 10, opensInDays: null);

        // Act
        MeetInProgress? meet = await FindAsync(_admin, slug);

        // Assert
        meet.ShouldBeNull();
    }

    [Fact]
    public async Task LeavesOut_AnInternationalMeetNotStarted()
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: 10, international: true);

        // Act
        MeetInProgress? meet = await FindAsync(_admin, slug);

        // Assert
        meet.ShouldBeNull();
    }

    [Fact]
    public async Task LeavesOut_AFinishedMeetWithoutLifters()
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: -5, published: false);

        // Act
        MeetInProgress? meet = await FindAsync(_admin, slug);

        // Assert
        meet.ShouldBeNull();
    }

    [Fact]
    public async Task LeavesOut_AFinishedPublishedMeetWhereEveryParticipationHasAnAttempt()
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: -5);
        await WeighInAsync(slug, attempts: true);

        // Act
        MeetInProgress? meet = await FindAsync(_admin, slug);

        // Assert
        meet.ShouldBeNull();
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public async Task ListsAFinishedMeet_ThroughThe30thDayAfterItsLastDay(int daysAgo, bool listed)
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: -daysAgo);
        await WeighInAsync(slug, attempts: false);

        // Act
        MeetInProgress? meet = await FindAsync(_admin, slug);

        // Assert
        (meet?.Status).ShouldBe(listed ? MeetProgress.ResultsMissing : null);
    }

    [Fact]
    public async Task ListsAPublishedMeetWithOneLifterWithoutAnAttempt_AsResultsMissing()
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: -5);
        await WeighInAsync(slug, attempts: true);
        await WeighInAsync(slug, attempts: false);

        // Act
        MeetInProgress? meet = await FindAsync(_admin, slug);

        // Assert
        (meet?.Status).ShouldBe(MeetProgress.ResultsMissing);
    }

    [Fact]
    public async Task ListsAFinishedMeetWithOnlyRegistrations_AsResultsMissing()
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: 30, opensInDays: -1);
        await RegisterAsync(slug);
        await UpdateMeetAsync(slug, startsInDays: -5, opensInDays: -35);

        // Act
        MeetInProgress? meet = await FindAsync(_admin, slug);

        // Assert
        (meet?.Status).ShouldBe(MeetProgress.ResultsMissing);
    }

    [Fact]
    public async Task IgnoresANoShow_BesideCompleteResults()
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: 30, opensInDays: -1);
        string lifter = await RegisterAsync(slug);
        await RegisterAsync(slug);
        await UpdateMeetAsync(slug, startsInDays: -5, opensInDays: -35, published: false);
        await WeighInAsync(slug, attempts: true, lifter);

        // Act
        MeetInProgress? meet = await FindAsync(_admin, slug);

        // Assert
        (meet?.Status).ShouldBe(MeetProgress.ResultsUnpublished);
    }

    [Fact]
    public async Task ListsATwoDayMeetOnItsLastDay_AsOngoing()
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: -1, endsInDays: 0);
        await AddGroupAsync(slug, await AddPlatformAsync(slug));

        // Act
        MeetInProgress? meet = await FindAsync(_operator, slug);

        // Assert
        meet.ShouldNotBeNull();
        meet.Status.ShouldBe(MeetProgress.Ongoing);
        meet.StartDate.ShouldBe(Today.AddDays(-1));
        meet.EndDate.ShouldBe(Today);
        meet.Platforms.ShouldBe([1]);
    }

    [Fact]
    public async Task ListsADomesticMeetHeldToday_WithoutPlatforms_WhenNoPlatformHasAGroup()
    {
        // Arrange
        string slug = await CreateMeetAsync(startsInDays: 0);
        await AddPlatformAsync(slug);

        // Act
        MeetInProgress? meet = await FindAsync(_operator, slug);

        // Assert
        meet.ShouldNotBeNull();
        meet.Status.ShouldBe(MeetProgress.Ongoing);
        meet.Platforms.ShouldBeEmpty();
    }

    [Fact]
    public async Task ListsMeetsHeldTodayFirst_ThenFinished_ThenNotStarted_EachByStartDate()
    {
        // Arrange
        string laterOpen = await CreateMeetAsync(startsInDays: 30, opensInDays: -1);
        string closed = await CreateMeetAsync(startsInDays: 10, opensInDays: -40);
        string finishedRecently = await CreateMeetAsync(startsInDays: -2, published: false);
        await WeighInAsync(finishedRecently, attempts: true);
        string finishedEarlier = await CreateMeetAsync(startsInDays: -6);
        await WeighInAsync(finishedEarlier, attempts: false);
        string today = await CreateMeetAsync(startsInDays: 0);
        string sinceYesterday = await CreateMeetAsync(startsInDays: -1, endsInDays: 1);
        string[] mine = [laterOpen, closed, finishedRecently, finishedEarlier, today, sinceYesterday];

        // Act
        List<MeetInProgress> meets = await ReadAsync(_admin);

        // Assert
        meets.Select(m => m.Slug).Where(mine.Contains)
            .ShouldBe([sinceYesterday, today, finishedEarlier, finishedRecently, closed, laterOpen]);
    }

    [Fact]
    public async Task ShowsTheAdminsList_ToAnAdminWhoIsAlsoAMeetOperator()
    {
        // Arrange
        HttpClient user = await CreateUserAsync(["Admin", "MeetOperator"], clubId: null);
        string slug = await CreateMeetAsync(startsInDays: 30, opensInDays: -1);

        // Act
        MeetInProgress? meet = await FindAsync(user, slug);

        // Assert
        (meet?.Status).ShouldBe(MeetProgress.RegistrationOpen);
    }

    private static async Task<List<MeetInProgress>> ReadAsync(HttpClient client)
    {
        HttpResponseMessage response = await client.GetAsync(Path, CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<List<MeetInProgress>>(CancellationToken.None))!;
    }

    private static async Task<MeetInProgress?> FindAsync(HttpClient client, string slug) =>
        (await ReadAsync(client)).SingleOrDefault(m => m.Slug == slug);

    private static async Task SignInAsync(HttpClient client, string userName, string password)
    {
        HttpResponseMessage login = await client.PostAsJsonAsync("/users/login", new LoginCommand(userName, password), CancellationToken.None);
        login.EnsureSuccessStatusCode();
        AuthenticatedResponse? token = await login.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
    }

    private HttpClient Client(Viewer viewer) => viewer == Viewer.Admin ? _admin : _operator;

    private async Task<string> CreateMeetAsync(int startsInDays, int? opensInDays = null, int? endsInDays = null, bool international = false, bool published = true, int? meetTypeId = null) =>
        (await CreateMeetWithTitleAsync(startsInDays, opensInDays, endsInDays, international, published, meetTypeId)).Slug;

    private async Task<(string Slug, string Title)> CreateMeetWithTitleAsync(int startsInDays, int? opensInDays = null, int? endsInDays = null, bool international = false, bool published = true, int? meetTypeId = null)
    {
        string title = $"Í vinnslu {Guid.NewGuid():N}";
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithTitle(title)
            .WithMeetTypeId(meetTypeId)
            .WithStartDate(Today.AddDays(startsInDays))
            .WithEndDate(endsInDays is int end ? Today.AddDays(end) : null)
            .WithRegistrationOpensOn(opensInDays is int opens ? Today.AddDays(opens) : null)
            .WithIsInternational(international)
            .WithShowTeamPoints(!international)
            .WithPublishedResults(published)
            .Build();

        HttpResponseMessage response = await _admin.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (response.Headers.Location!.ToString().TrimStart('/'), title);
    }

    private async Task UpdateMeetAsync(string slug, int startsInDays, int? opensInDays, bool published = true)
    {
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithStartDate(Today.AddDays(startsInDays))
            .WithRegistrationOpensOn(opensInDays is int opens ? Today.AddDays(opens) : null)
            .WithPublishedResults(published)
            .Build();

        (await _admin.PutAsJsonAsync($"/meets/{slug}", command, CancellationToken.None)).EnsureSuccessStatusCode();
    }

    private async Task<string> RegisterAsync(string slug)
    {
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, _clubId);
        await NominationTestApi.RegisterInClassAsync(_admin, slug, lifter);
        return lifter;
    }

    // Weighs a lifter in, a new one unless given, and with attempts records a good squat opener.
    private async Task WeighInAsync(string slug, bool attempts, string? lifter = null)
    {
        string athlete = lifter ?? await NominationTestApi.CreateLifterAsync(_admin, _clubId);
        HttpResponseMessage response = await NominationTestApi.WeighInAsync(_admin, slug, athlete, 82.0m);
        response.EnsureSuccessStatusCode();

        if (!attempts)
        {
            return;
        }

        int meetId = await NominationTestApi.MeetIdAsync(_admin, slug);
        int participationId = (await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None))!.ParticipationId;
        RecordAttemptCommand command = new RecordAttemptCommandBuilder().WithWeight(100.0m).WithGood(true).Build();
        (await _admin.PutAsJsonAsync($"/meets/{meetId}/participants/{participationId}/attempts/{(int)Discipline.Squat}/1", command, CancellationToken.None))
            .EnsureSuccessStatusCode();
    }

    private async Task<int> AddPlatformAsync(string slug)
    {
        HttpResponseMessage response = await _admin.PostAsync($"/meets/{slug}/preparation/platforms", null, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<int>(CancellationToken.None);
    }

    private async Task AddGroupAsync(string slug, int platformId) =>
        (await _admin.PostAsJsonAsync($"/meets/{slug}/preparation/groups", new AddGroupCommand(platformId), CancellationToken.None)).EnsureSuccessStatusCode();

    // Roles go into the token at sign-in, so the user signs in after they are given.
    private async Task<HttpClient> CreateUserAsync(string[] roles, int? clubId)
    {
        (int userId, CreateUserCommand command) = await ClubAdminTestApi.CreateUserAsync(_admin);

        if (roles.Length > 0)
        {
            (await _admin.PatchAsJsonAsync($"/users/{userId}/role", new ChangeUserRoleCommand(roles), CancellationToken.None)).EnsureSuccessStatusCode();
        }

        if (clubId is int club)
        {
            await ClubAdminTestApi.AppointAsync(_admin, userId, club);
        }

        HttpClient client = fixture.Factory!.CreateClient();
        _clients.Add(client);
        await SignInAsync(client, command.UserName, command.Password);
        return client;
    }
}
