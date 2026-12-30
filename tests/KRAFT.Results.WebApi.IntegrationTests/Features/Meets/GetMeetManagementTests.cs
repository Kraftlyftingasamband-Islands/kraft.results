using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

// The meet bar's links by viewer, meet and day (DOMAIN.md § Meet bar). Other tests share the database, so each test reads only its own meets.
[Collection(nameof(NominationsCollection))]
public sealed class GetMeetManagementTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int DeadliftMeetTypeId = 3;

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _operator = fixture.Factory!.CreateClient();
    private readonly HttpClient _anonymous = fixture.Factory!.CreateClient();
    private readonly List<HttpClient> _clients = [];

    public enum Period
    {
        Before,
        During,
        After,
    }

    public async ValueTask InitializeAsync()
    {
        await SignInAsync(_operator, TestSeedConstants.MeetOperatorUser.Username, TestSeedConstants.MeetOperatorUser.Password);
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
        // Arrange
        string meet = await CreateMeetAsync(Period.Before, withOpening: true);

        // Act
        HttpResponseMessage response = await _anonymous.GetAsync($"/meets/{meet}/management", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReturnsNotFound_ForAnUnknownMeet()
    {
        // Act
        HttpResponseMessage response = await _admin.GetAsync($"/meets/no-such-meet-{Guid.NewGuid():N}/management", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe("Meets.NotFound");
    }

    [Theory]
    [InlineData(Period.Before, false)]
    [InlineData(Period.During, false)]
    [InlineData(Period.After, false)]
    [InlineData(Period.Before, true)]
    [InlineData(Period.During, true)]
    [InlineData(Period.After, true)]
    public async Task ShowsNothing_ToASignedInUserWithoutARoleOrAClub(Period period, bool international)
    {
        // Arrange
        HttpClient user = await CreateUserAsync(meetOperator: false, clubId: null);
        string meet = international ? await CreateMeetAsync(period, international: true) : await CreateMeetWithPlatformAsync(period, withOpening: true);

        // Act
        MeetManagement management = await ReadAsync(user, meet);

        // Assert
        Links(management).ShouldBe(new Expected());
    }

    [Theory]
    [InlineData(Period.Before)]
    [InlineData(Period.During)]
    [InlineData(Period.After)]
    public async Task ShowsRegistrations_ToAClubAdmin_OnADomesticMeetWithAnOpeningDate(Period period)
    {
        // Arrange
        (_, HttpClient clubAdmin) = await CreateClubAdminAsync();
        string meet = await CreateMeetWithPlatformAsync(period, withOpening: true);

        // Act
        MeetManagement management = await ReadAsync(clubAdmin, meet);

        // Assert
        Links(management).ShouldBe(new Expected(Registrations: true));
    }

    [Theory]
    [InlineData(Period.Before)]
    [InlineData(Period.During)]
    [InlineData(Period.After)]
    public async Task ShowsRegistrations_ToAClubAdmin_OnADomesticMeetWithARegistrationOfTheClubsOwn(Period period)
    {
        // Arrange
        (int clubId, HttpClient clubAdmin) = await CreateClubAdminAsync();
        string meet = await CreateMeetAsync(Period.Before, withOpening: true);
        await RegisterAsync(meet, clubId);
        await UpdateMeetAsync(meet, period, withOpening: false);

        // Act
        MeetManagement management = await ReadAsync(clubAdmin, meet);

        // Assert
        Links(management).ShouldBe(new Expected(Registrations: true));
    }

    [Theory]
    [InlineData(Period.Before)]
    [InlineData(Period.During)]
    [InlineData(Period.After)]
    public async Task ShowsNothing_ToAClubAdmin_OnADomesticMeetWithoutAnOpeningDateOrARegistration(Period period)
    {
        // Arrange
        (_, HttpClient clubAdmin) = await CreateClubAdminAsync();
        string meet = await CreateMeetWithPlatformAsync(period, withOpening: false);

        // Act
        MeetManagement management = await ReadAsync(clubAdmin, meet);

        // Assert
        Links(management).ShouldBe(new Expected());
    }

    [Theory]
    [InlineData(Period.Before)]
    [InlineData(Period.During)]
    [InlineData(Period.After)]
    public async Task ShowsNothing_ToAClubAdmin_OnAnInternationalMeet(Period period)
    {
        // Arrange
        (_, HttpClient clubAdmin) = await CreateClubAdminAsync();
        string meet = await CreateMeetAsync(period, international: true);

        // Act
        MeetManagement management = await ReadAsync(clubAdmin, meet);

        // Assert
        Links(management).ShouldBe(new Expected());
    }

    [Theory]
    [InlineData(Period.Before, true, false)]
    [InlineData(Period.During, true, true)]
    [InlineData(Period.After, false, false)]
    public async Task ShowsPreparationAndPlatforms_ToAMeetOperator_OnADomesticMeet(Period period, bool preparation, bool platforms)
    {
        // Arrange
        string meet = await CreateMeetWithPlatformAsync(period, withOpening: true);

        // Act
        MeetManagement management = await ReadAsync(_operator, meet);

        // Assert
        Links(management).ShouldBe(new Expected(Preparation: preparation, Platforms: platforms ? [1] : []));
    }

    [Theory]
    [InlineData(Period.Before)]
    [InlineData(Period.During)]
    [InlineData(Period.After)]
    public async Task ShowsNothing_ToAMeetOperator_OnAnInternationalMeet(Period period)
    {
        // Arrange
        string meet = await CreateMeetAsync(period, international: true);

        // Act
        MeetManagement management = await ReadAsync(_operator, meet);

        // Assert
        Links(management).ShouldBe(new Expected());
    }

    [Theory]
    [InlineData(Period.Before, true, false)]
    [InlineData(Period.During, true, true)]
    [InlineData(Period.After, false, false)]
    public async Task ShowsEveryLinkOfTheDay_ToAnAdmin_OnADomesticMeetWithAnOpeningDate(Period period, bool preparation, bool platforms)
    {
        // Arrange
        string meet = await CreateMeetWithPlatformAsync(period, withOpening: true);

        // Act
        MeetManagement management = await ReadAsync(_admin, meet);

        // Assert
        Links(management).ShouldBe(new Expected(true, preparation, platforms ? [1] : [], true));
    }

    [Theory]
    [InlineData(Period.Before)]
    [InlineData(Period.During)]
    [InlineData(Period.After)]
    public async Task ShowsRegistrations_ToAnAdmin_OnADomesticMeetWithAnyClubsRegistration(Period period)
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await CreateMeetAsync(Period.Before, withOpening: true);
        await RegisterAsync(meet, clubId);
        await UpdateMeetAsync(meet, period, withOpening: false);

        // Act
        MeetManagement management = await ReadAsync(_admin, meet);

        // Assert
        management.ShowsRegistrations.ShouldBeTrue();
    }

    [Theory]
    [InlineData(Period.Before, true, false)]
    [InlineData(Period.During, true, true)]
    [InlineData(Period.After, false, false)]
    public async Task LeavesOutRegistrations_ForAnAdmin_OnADomesticMeetWithNeitherAnOpeningDateNorARegistration(Period period, bool preparation, bool platforms)
    {
        // Arrange
        string meet = await CreateMeetWithPlatformAsync(period, withOpening: false);

        // Act
        MeetManagement management = await ReadAsync(_admin, meet);

        // Assert
        Links(management).ShouldBe(new Expected(false, preparation, platforms ? [1] : [], true));
    }

    [Theory]
    [InlineData(Period.Before)]
    [InlineData(Period.During)]
    [InlineData(Period.After)]
    public async Task ShowsOnlyResultsEntryAndEdit_ToAnAdmin_OnAnInternationalMeet(Period period)
    {
        // Arrange
        string meet = await CreateMeetAsync(period, international: true);

        // Act
        MeetManagement management = await ReadAsync(_admin, meet);

        // Assert
        Links(management).ShouldBe(new Expected(Admin: true));
    }

    [Fact]
    public async Task ShowsRegistrations_ForAnOpeningDateStillAhead()
    {
        // Arrange
        (_, HttpClient clubAdmin) = await CreateClubAdminAsync();
        string meet = await CreateMeetAsync(startsInDays: 60, opensInDays: 10);

        // Act
        MeetManagement forAdmin = await ReadAsync(_admin, meet);
        MeetManagement forClubAdmin = await ReadAsync(clubAdmin, meet);

        // Assert
        forAdmin.ShowsRegistrations.ShouldBeTrue();
        forClubAdmin.ShowsRegistrations.ShouldBeTrue();
    }

    [Fact]
    public async Task AfterTheOpeningDateIsCleared_ShowsRegistrationsToTheAdminAndTheLiftersClub_AndNotToAnotherClub()
    {
        // Arrange
        (int clubId, HttpClient clubAdmin) = await CreateClubAdminAsync();
        (_, HttpClient otherClubAdmin) = await CreateClubAdminAsync();
        string meet = await CreateMeetAsync(Period.Before, withOpening: true);
        await RegisterAsync(meet, clubId);
        await UpdateMeetAsync(meet, Period.Before, withOpening: false);

        // Act
        MeetManagement forAdmin = await ReadAsync(_admin, meet);
        MeetManagement forClubAdmin = await ReadAsync(clubAdmin, meet);
        MeetManagement forOtherClubAdmin = await ReadAsync(otherClubAdmin, meet);

        // Assert
        forAdmin.ShowsRegistrations.ShouldBeTrue();
        forClubAdmin.ShowsRegistrations.ShouldBeTrue();
        Links(forOtherClubAdmin).ShouldBe(new Expected());
    }

    [Fact]
    public async Task LeavesOutRegistrations_WhenTheOnlyRegistrationIsWithdrawn()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string meet = await CreateMeetAsync(Period.Before, withOpening: true);
        int nominationId = await RegisterAsync(meet, clubId);
        (await NominationTestApi.DeleteAsync(_admin, meet, nominationId)).EnsureSuccessStatusCode();
        await UpdateMeetAsync(meet, Period.Before, withOpening: false);

        // Act
        MeetManagement management = await ReadAsync(_admin, meet);

        // Assert
        management.ShowsRegistrations.ShouldBeFalse();
    }

    [Fact]
    public async Task LeavesOutRegistrations_WhenTheOnlyNominationIsAnUnansweredRequest()
    {
        // Arrange
        (int clubId, HttpClient clubAdmin) = await CreateClubAdminAsync();
        string meet = await CreateMeetAsync(Period.Before, withOpening: true);
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        ClaimTestUser lifter = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _clients.Add(lifter.Client);
        await AthleteClaimTestApi.LinkAsync(_admin, lifter, athlete);
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, athlete);
        (await lifter.Client.PostAsJsonAsync($"/meets/{meet}/nominations/requests", new RequestNominationCommand("open", weightCategoryId), CancellationToken.None)).EnsureSuccessStatusCode();
        await UpdateMeetAsync(meet, Period.Before, withOpening: false);

        // Act
        MeetManagement forAdmin = await ReadAsync(_admin, meet);
        MeetManagement forClubAdmin = await ReadAsync(clubAdmin, meet);

        // Assert
        forAdmin.ShowsRegistrations.ShouldBeFalse();
        forClubAdmin.ShowsRegistrations.ShouldBeFalse();
    }

    [Fact]
    public async Task ListsOnlyPlatformsWithAGroup()
    {
        // Arrange
        string meet = await CreateMeetAsync(Period.During, withOpening: true);
        await AddPlatformAsync(meet);
        int second = await AddPlatformAsync(meet);
        await AddGroupAsync(meet, second);

        // Act
        MeetManagement management = await ReadAsync(_operator, meet);

        // Assert
        management.Platforms.ShouldBe([2]);
    }

    [Fact]
    public async Task ListsNoPlatforms_WhenTheMeetHasNone()
    {
        // Arrange
        string meet = await CreateMeetAsync(Period.During, withOpening: true);

        // Act
        MeetManagement management = await ReadAsync(_admin, meet);

        // Assert
        Links(management).ShouldBe(new Expected(true, true, [], true));
    }

    [Fact]
    public async Task LeavesOutOnlyRacks_OnADeadliftOnlyMeet()
    {
        // Arrange
        string meet = await CreateMeetAsync(startsInDays: 0, opensInDays: -30, meetTypeId: DeadliftMeetTypeId);
        await AddGroupAsync(meet, await AddPlatformAsync(meet));

        // Act
        MeetManagement management = await ReadAsync(_admin, meet);

        // Assert
        Links(management).ShouldBe(new Expected(true, true, [1], true, Racks: false));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public async Task ShowsRacks_OnAMeetWithTheBenchPressButNoSquat(int meetTypeId)
    {
        // Arrange
        string meet = await CreateMeetAsync(startsInDays: 0, opensInDays: null, meetTypeId: meetTypeId);

        // Act
        MeetManagement management = await ReadAsync(_operator, meet);

        // Assert
        management.ShowsRacks.ShouldBeTrue();
    }

    [Fact]
    public async Task ShowsPreparationAndPlatforms_OnTheLastDayOfATwoDayMeet()
    {
        // Arrange
        string meet = await CreateMeetAsync(startsInDays: -1, opensInDays: -31, endsInDays: 0);
        await AddGroupAsync(meet, await AddPlatformAsync(meet));

        // Act
        MeetManagement management = await ReadAsync(_operator, meet);

        // Assert
        Links(management).ShouldBe(new Expected(Preparation: true, Platforms: [1]));
    }

    [Theory]
    [InlineData(Period.Before, false)]
    [InlineData(Period.During, true)]
    public async Task ShowsTheLinksOfBothRoles_ToAMeetOperatorWhoIsAlsoAClubAdmin(Period period, bool platforms)
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        HttpClient user = await CreateUserAsync(meetOperator: true, clubId);
        string meet = await CreateMeetWithPlatformAsync(period, withOpening: true);

        // Act
        MeetManagement management = await ReadAsync(user, meet);

        // Assert
        Links(management).ShouldBe(new Expected(Registrations: true, Preparation: true, Platforms: platforms ? [1] : []));
    }

    private static int StartsInDays(Period period) => period switch
    {
        Period.Before => 30,
        Period.During => 0,
        _ => -5,
    };

    private static Expected Links(MeetManagement management) =>
        new(
            management.ShowsRegistrations,
            management.ShowsPreparation,
            [.. management.Platforms],
            management.ShowsResultsEntry && management.ShowsEdit,
            management.ShowsResultsEntry != management.ShowsEdit,
            management.ShowsRacks);

    private static async Task<MeetManagement> ReadAsync(HttpClient client, string meet)
    {
        HttpResponseMessage response = await client.GetAsync($"/meets/{meet}/management", CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<MeetManagement>(CancellationToken.None))!;
    }

    private static async Task SignInAsync(HttpClient client, string userName, string password)
    {
        HttpResponseMessage login = await client.PostAsJsonAsync("/users/login", new LoginCommand(userName, password), CancellationToken.None);
        login.EnsureSuccessStatusCode();
        AuthenticatedResponse? token = await login.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
    }

    private Task<string> CreateMeetAsync(Period period, bool withOpening = false, bool international = false) =>
        CreateMeetAsync(StartsInDays(period), withOpening ? StartsInDays(period) - 30 : null, international: international);

    private async Task<string> CreateMeetAsync(int startsInDays, int? opensInDays, int? endsInDays = null, bool international = false, int? meetTypeId = null)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithMeetTypeId(meetTypeId)
            .WithStartDate(NominationTestApi.Today.AddDays(startsInDays))
            .WithEndDate(endsInDays is int end ? NominationTestApi.Today.AddDays(end) : null)
            .WithRegistrationOpensOn(opensInDays is int opens ? NominationTestApi.Today.AddDays(opens) : null)
            .WithIsInternational(international)
            .WithShowTeamPoints(!international)
            .Build();

        HttpResponseMessage response = await _admin.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return response.Headers.Location!.ToString().TrimStart('/');
    }

    // A domestic meet with one platform that has a group.
    private async Task<string> CreateMeetWithPlatformAsync(Period period, bool withOpening)
    {
        string meet = await CreateMeetAsync(period, withOpening);
        await AddGroupAsync(meet, await AddPlatformAsync(meet));
        return meet;
    }

    private async Task UpdateMeetAsync(string meet, Period period, bool withOpening)
    {
        int startsInDays = StartsInDays(period);
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithStartDate(NominationTestApi.Today.AddDays(startsInDays))
            .WithRegistrationOpensOn(withOpening ? NominationTestApi.Today.AddDays(startsInDays - 30) : null)
            .Build();

        (await _admin.PutAsJsonAsync($"/meets/{meet}", command, CancellationToken.None)).EnsureSuccessStatusCode();
    }

    private async Task<int> RegisterAsync(string meet, int clubId)
    {
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        (int nominationId, _) = await NominationTestApi.RegisterInClassAsync(_admin, meet, lifter);
        return nominationId;
    }

    private async Task<int> AddPlatformAsync(string meet)
    {
        HttpResponseMessage response = await _admin.PostAsync($"/meets/{meet}/preparation/platforms", null, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<int>(CancellationToken.None);
    }

    private async Task AddGroupAsync(string meet, int platformId) =>
        (await _admin.PostAsJsonAsync($"/meets/{meet}/preparation/groups", new AddGroupCommand(platformId), CancellationToken.None)).EnsureSuccessStatusCode();

    private async Task<(int ClubId, HttpClient Client)> CreateClubAdminAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        return (clubId, await CreateUserAsync(meetOperator: false, clubId));
    }

    // Roles go into the token at sign-in, so the user signs in after both are given.
    private async Task<HttpClient> CreateUserAsync(bool meetOperator, int? clubId)
    {
        (int userId, CreateUserCommand command) = await ClubAdminTestApi.CreateUserAsync(_admin);

        if (meetOperator)
        {
            (await _admin.PatchAsJsonAsync($"/users/{userId}/role", new ChangeUserRoleCommand(["MeetOperator"]), CancellationToken.None)).EnsureSuccessStatusCode();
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

    // The links as a value, so a test compares them whole. Admin stands for both "Skrá úrslit" and "Breyta";
    // Split flags an answer that gives one without the other. Racks follows Preparation unless a test says otherwise.
    private sealed record class Expected(
        bool Registrations = false,
        bool Preparation = false,
        int[]? Platforms = null,
        bool Admin = false,
        bool Split = false,
        bool? Racks = null)
    {
        private bool ShowsRacks => Racks ?? Preparation;

        public bool Equals(Expected? other) =>
            other is not null
            && Registrations == other.Registrations
            && Preparation == other.Preparation
            && (Platforms ?? []).SequenceEqual(other.Platforms ?? [])
            && Admin == other.Admin
            && Split == other.Split
            && ShowsRacks == other.ShowsRacks;

        public override int GetHashCode() => HashCode.Combine(Registrations, Preparation, Admin, Split, ShowsRacks);

        public override string ToString() =>
            $"Registrations={Registrations}, Preparation={Preparation}, Platforms=[{string.Join(",", Platforms ?? [])}], Admin={Admin}, Split={Split}, Racks={ShowsRacks}";
    }
}
