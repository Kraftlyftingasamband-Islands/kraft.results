using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

// A club's lifter is recent when they competed this year or last, or started their club entry then (DOMAIN.md § Registration).
[Collection(nameof(NominationsCollection))]
public sealed class RecentLifterTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly List<ClaimTestUser> _users = [];
    private HttpClient _admin = null!;
    private RecordComputationChannel _channel = null!;

    private static DateOnly Today => NominationTestApi.Today;

    private static DateOnly StartOfPreviousYear => new(Today.Year - 1, 1, 1);

    private static DateOnly LongAgo => new(Today.Year - 3, 1, 1);

    public ValueTask InitializeAsync()
    {
        (_admin, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();
        return ValueTask.CompletedTask;
    }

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
    public async Task ClubLifter_IsRecent_WhenTheyCompetedLastYear()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: LongAgo);
        await NominationTestApi.CompeteAsync(_admin, _channel, lifter, StartOfPreviousYear, bodyWeight: 80m);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Others.Single(l => l.AthleteSlug == lifter).IsRecent.ShouldBeTrue();
    }

    [Fact]
    public async Task ClubLifter_IsRecent_WhenTheirOnlyRecentResultIsDisqualified()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: LongAgo);
        await NominationTestApi.CompeteAsync(_admin, _channel, lifter, Today, bodyWeight: 80m, disqualified: true);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Others.Single(l => l.AthleteSlug == lifter).IsRecent.ShouldBeTrue();
    }

    [Fact]
    public async Task ClubLifter_IsRecent_WhenTheirClubEntryStartedLastYear()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: StartOfPreviousYear);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Others.Single(l => l.AthleteSlug == lifter).IsRecent.ShouldBeTrue();
    }

    [Fact]
    public async Task ClubLifter_IsNotRecent_WhenTheyLastCompetedBeforeLastYear()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: LongAgo);
        await NominationTestApi.CompeteAsync(_admin, _channel, lifter, StartOfPreviousYear.AddDays(-1), bodyWeight: 80m);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        ClubLifter row = page.Others.Single(l => l.AthleteSlug == lifter);
        row.Status.ShouldBe(ClubLifterStatus.Registrable);
        row.IsRecent.ShouldBeFalse();
    }

    [Fact]
    public async Task ClubLifter_IsNotRecent_WhenTheirRecentClubEntryIsEstimated()
    {
        // Arrange — no endpoint marks an entry estimated; only the AddClubHistory migration did
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: StartOfPreviousYear);
        await fixture.ExecuteSqlAsync($"UPDATE ClubHistory SET IsEstimated = 1 WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {lifter})");
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Others.Single(l => l.AthleteSlug == lifter).IsRecent.ShouldBeFalse();
    }

    [Fact]
    public async Task ClubLifter_IsRecent_WhenRefused()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-40));
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        ClubLifter row = page.Others.Single(l => l.AthleteSlug == lifter);
        row.Status.ShouldBe(ClubLifterStatus.Refused);
        row.IsRecent.ShouldBeTrue();
    }

    [Fact]
    public async Task Page_ListsRecentLiftersBeforeOthersOfTheSameStatus_ThenByName()
    {
        // Arrange — the names sort the other way round, so only recency puts the recent lifter first
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string notRecent = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: LongAgo, firstName: "0000");
        string recent = await NominationTestApi.CreateLifterAsync(_admin, clubId, firstName: "Ööö");
        string lacksKennitala = await NominationTestApi.CreateLifterAsync(_admin, clubId, withKennitala: false, firstName: "0000");
        string meet = await NominationTestApi.CreateMeetAsync(_admin, ageGroups: MeetAgeGroups.Open);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Others.Select(l => l.AthleteSlug).ShouldBe([recent, notRecent, lacksKennitala]);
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
