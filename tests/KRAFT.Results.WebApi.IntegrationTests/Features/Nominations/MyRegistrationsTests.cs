using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

[Collection(nameof(NominationsCollection))]
public sealed class MyRegistrationsTests(CollectionFixture fixture) : IAsyncDisposable
{
    private const string Path = "/users/me/nominations";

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
    public async Task LinkedUser_SeesOwnRegistration()
    {
        // Arrange
        (ClaimTestUser user, string lifter, _) = await CreateLinkedLifterAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, ageGroups: MeetAgeGroups.Open);
        await RegisterAsAdminAsync(meet, lifter);
        AdminRegisteredLifter registered = (await NominationTestApi.ReadAllAsync(_admin, meet)).Registered.Single(r => r.AthleteSlug == lifter);

        // Act
        IReadOnlyList<MyRegistration> rows = await ReadAsync(user.Client);

        // Assert
        MyRegistration row = rows.ShouldHaveSingleItem();
        row.MeetSlug.ShouldBe(meet);
        row.StartDate.ShouldBe(Today.AddDays(30));
        row.AgeGroups.ShouldBe(MeetAgeGroups.Open);
        row.AgeCategory.ShouldBe("Opinn flokkur");
        row.WeightCategory.ShouldBe(registered.WeightCategory);
        row.Status.ShouldBe(MyRegistrationStatus.Registered);
        row.RemovalReason.ShouldBeNull();
        row.Ineligibility.ShouldBeEmpty();
    }

    [Fact]
    public async Task OtherLiftersRegistrations_AreNotListed()
    {
        // Arrange
        (ClaimTestUser user, _, int clubId) = await CreateLinkedLifterAsync();
        string other = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await RegisterAsAdminAsync(meet, other);

        // Act
        IReadOnlyList<MyRegistration> rows = await ReadAsync(user.Client);

        // Assert
        rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task Anonymous_IsUnauthorized()
    {
        // Arrange
        using HttpClient visitor = fixture.Factory!.CreateClient();

        // Act
        HttpResponseMessage response = await visitor.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UserWithoutLinkedAthlete_IsForbidden()
    {
        // Arrange
        ClaimTestUser user = await CreateUserAsync();

        // Act
        HttpResponseMessage response = await user.Client.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadProblemTitleAsync(response)).ShouldBe(ErrorCodes.NominationsNoLinkedAthlete);
    }

    [Fact]
    public async Task UserWithWaitingClaim_IsForbidden()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.RequestClaimAsync(user.Client, lifter);

        // Act
        HttpResponseMessage response = await user.Client.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task UndoneClaim_IsForbidden()
    {
        // Arrange
        (ClaimTestUser user, _, _) = await CreateLinkedLifterAsync();
        (await AthleteClaimTestApi.PostAsync(user.Client, "/users/me/athlete/undo")).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await user.Client.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RegistrationRemovedByKraft_ShowsReason()
    {
        // Arrange
        (ClaimTestUser user, string lifter, _) = await CreateLinkedLifterAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RegisterAsAdminAsync(meet, lifter);
        (await NominationTestApi.RemoveAsync(_admin, meet, nominationId, "Greiddi ekki")).EnsureSuccessStatusCode();

        // Act
        IReadOnlyList<MyRegistration> rows = await ReadAsync(user.Client);

        // Assert
        MyRegistration row = rows.ShouldHaveSingleItem();
        row.Status.ShouldBe(MyRegistrationStatus.RemovedByKraft);
        row.RemovalReason.ShouldBe("Greiddi ekki");
    }

    [Fact]
    public async Task RegistrationWithdrawnByClub_ShowsWithoutReason()
    {
        // Arrange
        (ClaimTestUser user, string lifter, _) = await CreateLinkedLifterAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RegisterAsAdminAsync(meet, lifter);
        (await NominationTestApi.DeleteAsync(_admin, meet, nominationId)).EnsureSuccessStatusCode();

        // Act
        IReadOnlyList<MyRegistration> rows = await ReadAsync(user.Client);

        // Assert
        MyRegistration row = rows.ShouldHaveSingleItem();
        row.Status.ShouldBe(MyRegistrationStatus.WithdrawnByClub);
        row.RemovalReason.ShouldBeNull();
    }

    [Fact]
    public async Task RegistrationAgainAfterWithdrawal_ShowsOnlyActiveOne()
    {
        // Arrange
        (ClaimTestUser user, string lifter, _) = await CreateLinkedLifterAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int nominationId = await RegisterAsAdminAsync(meet, lifter);
        (await NominationTestApi.RemoveAsync(_admin, meet, nominationId, "Rangur flokkur")).EnsureSuccessStatusCode();
        await RegisterAsAdminAsync(meet, lifter);

        // Act
        IReadOnlyList<MyRegistration> rows = await ReadAsync(user.Client);

        // Assert
        rows.ShouldHaveSingleItem().Status.ShouldBe(MyRegistrationStatus.Registered);
    }

    [Fact]
    public async Task LatestWithdrawal_IsShown_WhenWithdrawnTwice()
    {
        // Arrange
        (ClaimTestUser user, string lifter, _) = await CreateLinkedLifterAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int first = await RegisterAsAdminAsync(meet, lifter);
        (await NominationTestApi.RemoveAsync(_admin, meet, first, "Rangur flokkur")).EnsureSuccessStatusCode();
        int second = await RegisterAsAdminAsync(meet, lifter);
        (await NominationTestApi.DeleteAsync(_admin, meet, second)).EnsureSuccessStatusCode();

        // Act
        IReadOnlyList<MyRegistration> rows = await ReadAsync(user.Client);

        // Assert
        rows.ShouldHaveSingleItem().Status.ShouldBe(MyRegistrationStatus.WithdrawnByClub);
    }

    [Fact]
    public async Task EndedMeet_IsNotListed()
    {
        // Arrange
        (ClaimTestUser user, string lifter, _) = await CreateLinkedLifterAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await RegisterAsAdminAsync(meet, lifter);
        await MoveMeetAsync(meet, Today.AddDays(-2), Today.AddDays(-1));

        // Act
        IReadOnlyList<MyRegistration> rows = await ReadAsync(user.Client);

        // Assert
        rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task MeetOnItsLastDay_IsListed()
    {
        // Arrange
        (ClaimTestUser user, string lifter, _) = await CreateLinkedLifterAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await RegisterAsAdminAsync(meet, lifter);
        await MoveMeetAsync(meet, Today.AddDays(-1), Today);

        // Act
        IReadOnlyList<MyRegistration> rows = await ReadAsync(user.Client);

        // Assert
        rows.ShouldHaveSingleItem().MeetSlug.ShouldBe(meet);
    }

    [Fact]
    public async Task Registrations_AreSortedByStartDate()
    {
        // Arrange
        (ClaimTestUser user, string lifter, _) = await CreateLinkedLifterAsync();
        string later = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 50);
        string sooner = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 30);
        await RegisterAsAdminAsync(later, lifter);
        await RegisterAsAdminAsync(sooner, lifter);

        // Act
        IReadOnlyList<MyRegistration> rows = await ReadAsync(user.Client);

        // Assert
        rows.Select(r => r.MeetSlug).ShouldBe([sooner, later]);
    }

    [Fact]
    public async Task NewBan_ShowsAsIneligibility()
    {
        // Arrange
        (ClaimTestUser user, string lifter, _) = await CreateLinkedLifterAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await RegisterAsAdminAsync(meet, lifter);

        // Act
        await BanAsync(lifter);

        // Assert
        (await ReadAsync(user.Client)).ShouldHaveSingleItem().Ineligibility.ShouldBe([ErrorCodes.NominationsAthleteBanned]);
    }

    [Fact]
    public async Task MissingKennitala_IsNotShownAsIneligibility()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, withKennitala: false);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, lifter);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        await RegisterAsAdminAsync(meet, lifter);

        // Act
        IReadOnlyList<MyRegistration> rows = await ReadAsync(user.Client);

        // Assert
        rows.ShouldHaveSingleItem().Ineligibility.ShouldBeEmpty();
    }

    private static async Task<IReadOnlyList<MyRegistration>> ReadAsync(HttpClient client)
    {
        HttpResponseMessage response = await client.GetAsync(Path, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<MyRegistration>>(CancellationToken.None))!;
    }

    private static async Task<string?> ReadProblemTitleAsync(HttpResponseMessage response)
    {
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken.None));
        return body.RootElement.TryGetProperty("title", out JsonElement title) ? title.GetString() : null;
    }

    private async Task<ClaimTestUser> CreateUserAsync()
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(user);
        return user;
    }

    private async Task<(ClaimTestUser User, string Lifter, int ClubId)> CreateLinkedLifterAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, lifter);
        return (user, lifter, clubId);
    }

    private async Task<int> RegisterAsAdminAsync(string meet, string lifter)
    {
        int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, lifter);
        HttpResponseMessage response = await NominationTestApi.PostAsync(_admin, meet, lifter, "open", weightCategoryId);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreatedNomination>(CancellationToken.None))!.NominationId;
    }

    private async Task MoveMeetAsync(string meet, DateOnly startDate, DateOnly endDate)
    {
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle($"Moved {Guid.NewGuid():N}")
            .WithStartDate(startDate)
            .WithEndDate(endDate)
            .WithRegistrationOpensOn(startDate.AddDays(-30))
            .Build();

        HttpResponseMessage response = await _admin.PutAsJsonAsync($"/meets/{meet}", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    private Task BanAsync(string lifter)
    {
        DateTime from = Today.ToDateTime(TimeOnly.MinValue);
        DateTime to = Today.AddDays(60).ToDateTime(TimeOnly.MinValue);
        return fixture.ExecuteSqlAsync(
            $"INSERT INTO Bans (AthleteId, FromDate, ToDate) SELECT AthleteId, {from}, {to} FROM Athletes WHERE Slug = {lifter}");
    }
}
