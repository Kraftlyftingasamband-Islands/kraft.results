using System.Net.Http.Json;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

// "Næstu mót" on the club admin panel; other tests in the collection add meets too, so each test reads its own.
[Collection(nameof(NominationsCollection))]
public sealed class ClubUpcomingMeetsTests(CollectionFixture fixture) : IAsyncDisposable
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly List<ClaimTestUser> _users = [];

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
    public async Task Panel_ListsOpenMeetWithClubsRegisteredCount()
    {
        // Arrange
        (int clubId, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 40);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(clubAdmin.Client, clubSlug);

        // Assert
        ClubUpcomingMeet row = panel.UpcomingMeets.Single(m => m.Slug == meet);
        row.Window.ShouldBe(NominationWindow.Open);
        row.RegisteredCount.ShouldBe(1);
        row.StartDate.ShouldBe(NominationTestApi.Today.AddDays(40));
        row.Deadlines.RegistrationCloses.ShouldBe(NominationTestApi.Today.AddDays(19));
        row.ClassesChangeable.ShouldBeTrue();
    }

    [Fact]
    public async Task Panel_ListsOpenMeetWithNoneRegistered()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(clubAdmin.Client, clubSlug);

        // Assert
        panel.UpcomingMeets.Single(m => m.Slug == meet).RegisteredCount.ShouldBe(0);
    }

    [Theory]
    [InlineData(14, true)]
    [InlineData(13, false)]
    public async Task Panel_ListsClosedMeetWithClubsRegistrations_AndWhetherClassesCanChange(int startsInDays, bool expected)
    {
        // Arrange
        (int clubId, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays);

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(clubAdmin.Client, clubSlug);

        // Assert
        ClubUpcomingMeet row = panel.UpcomingMeets.Single(m => m.Slug == meet);
        row.Window.ShouldBe(NominationWindow.Closed);
        row.RegisteredCount.ShouldBe(1);
        row.ClassesChangeable.ShouldBe(expected);
    }

    [Fact]
    public async Task Panel_LeavesOutClosedMeetWithOnlyOtherClubsRegistrations()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        (int otherClubId, _, ClaimTestUser otherClubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, otherClubId);
        await NominationTestApi.RegisterAsync(otherClubAdmin.Client, meet, lifter);
        await NominationTestApi.MoveMeetAsync(_admin, meet, 10);

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(clubAdmin.Client, clubSlug);

        // Assert
        panel.UpcomingMeets.ShouldNotContain(m => m.Slug == meet);
    }

    [Fact]
    public async Task Panel_LeavesOutMeetThatHasStarted()
    {
        // Arrange
        (int clubId, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);
        await NominationTestApi.MoveMeetAsync(_admin, meet, 0);

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(clubAdmin.Client, clubSlug);

        // Assert
        panel.UpcomingMeets.ShouldNotContain(m => m.Slug == meet);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(null)]
    public async Task Panel_LeavesOutMeetNotOpenForRegistration(int? opensInDays)
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, opensInDays: opensInDays);

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(clubAdmin.Client, clubSlug);

        // Assert
        panel.UpcomingMeets.ShouldNotContain(m => m.Slug == meet);
    }

    [Fact]
    public async Task Panel_OrdersMeetsByStartDate()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string later = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 50);
        string sooner = await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 45);

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(clubAdmin.Client, clubSlug);

        // Assert
        panel.UpcomingMeets.Select(m => m.StartDate).ShouldBeInOrder(SortDirection.Ascending);
        panel.UpcomingMeets.Select(m => m.Slug).Where(s => s == later || s == sooner).ShouldBe([sooner, later]);
    }

    [Fact]
    public async Task Panel_NamesTheNextMeetToOpen()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        await NominationTestApi.CreateMeetAsync(_admin, startsInDays: 400, opensInDays: 300);

        // Act
        ClubAdminPanel panel = await ReadPanelAsync(clubAdmin.Client, clubSlug);

        // Assert
        panel.NextOpening.ShouldNotBeNull();
        panel.NextOpening.RegistrationOpensOn.ShouldBeGreaterThan(NominationTestApi.Today);
        panel.NextOpening.RegistrationOpensOn.ShouldBeLessThanOrEqualTo(NominationTestApi.Today.AddDays(300));
    }

    private static async Task<ClubAdminPanel> ReadPanelAsync(HttpClient client, string clubSlug) =>
        (await client.GetFromJsonAsync<ClubAdminPanel>($"/teams/{clubSlug}/admin-panel", CancellationToken.None))!;

    private async Task<(int ClubId, string ClubSlug, ClaimTestUser ClubAdmin)> CreateClubWithAdminAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser clubAdmin = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(clubAdmin);
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);

        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        string clubSlug = await dbContext.Set<Club>()
            .Where(c => c.ClubId == clubId)
            .Select(c => c.Slug)
            .SingleAsync(CancellationToken.None);

        return (clubId, clubSlug, clubAdmin);
    }
}
