using System.Net.Http.Json;
using System.Security.Cryptography;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

// The class of the lifter's latest recent result is suggested when registering (DOMAIN.md § Registration).
[Collection(nameof(NominationsCollection))]
public sealed class SuggestedWeightCategoryTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly List<ClaimTestUser> _users = [];
    private HttpClient _admin = null!;
    private RecordComputationChannel _channel = null!;

    public enum NotCounted
    {
        Disqualified,
        NoAttempts,
        UnpublishedResults,
        BeforePreviousYear,
        FutureMeet,
    }

    private static DateOnly Today => NominationTestApi.Today;

    private static DateOnly StartOfPreviousYear => new(Today.Year - 1, 1, 1);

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
    public async Task ClubLifter_SuggestsTheClassOfTheLatestRecentResult()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await CreateLongStandingLifterAsync(clubId);
        await CompeteAsync(lifter, StartOfPreviousYear, bodyWeight: 90m);
        int latest = await CompeteAsync(lifter, Today, bodyWeight: 80m);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        ClubLifter row = page.Others.Single(l => l.AthleteSlug == lifter);
        row.SuggestedWeightCategoryId.ShouldBe(await WeightCategoryIdAsync(latest));
        row.SuggestedFromMeetOn.ShouldBe(Today);
    }

    [Fact]
    public async Task ClubLifter_SuggestsTheLatestResultsClass_EvenWhenTheMeetDoesNotOfferIt()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await CreateLongStandingLifterAsync(clubId);
        int latest = await CompeteAsync(lifter, StartOfPreviousYear, bodyWeight: 70m, ageCategorySlug: "junior");
        string meet = await NominationTestApi.CreateMeetAsync(_admin, ageGroups: MeetAgeGroups.Open);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        ClubLifter row = page.Others.Single(l => l.AthleteSlug == lifter);
        row.SuggestedWeightCategoryId.ShouldBe(await WeightCategoryIdAsync(latest));
        row.SuggestedFromMeetOn.ShouldBe(StartOfPreviousYear);
    }

    [Theory]
    [InlineData(NotCounted.Disqualified)]
    [InlineData(NotCounted.NoAttempts)]
    [InlineData(NotCounted.UnpublishedResults)]
    [InlineData(NotCounted.BeforePreviousYear)]
    [InlineData(NotCounted.FutureMeet)]
    public async Task ClubLifter_SuggestsNothing_WhenTheOnlyResultDoesNotCount(NotCounted reason)
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await CreateLongStandingLifterAsync(clubId);
        await CompeteNotCountedAsync(lifter, reason);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        ClubLifter row = page.Others.Single(l => l.AthleteSlug == lifter);
        row.Status.ShouldBe(ClubLifterStatus.Registrable);
        row.SuggestedWeightCategoryId.ShouldBeNull();
        row.SuggestedFromMeetOn.ShouldBeNull();
    }

    [Fact]
    public async Task ClubLifter_SuggestsAnOlderRecentResult_WhenTheLatestIsDisqualified()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await CreateLongStandingLifterAsync(clubId);
        int counted = await CompeteAsync(lifter, StartOfPreviousYear, bodyWeight: 90m);
        await CompeteAsync(lifter, Today, bodyWeight: 80m, disqualified: true);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        ClubLifter row = page.Others.Single(l => l.AthleteSlug == lifter);
        row.SuggestedWeightCategoryId.ShouldBe(await WeightCategoryIdAsync(counted));
        row.SuggestedFromMeetOn.ShouldBe(StartOfPreviousYear);
    }

    [Fact]
    public async Task ClubLifter_SuggestsNothing_WhenTheLifterCannotBeRegistered()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await CreateLongStandingLifterAsync(clubId);
        await CompeteAsync(lifter, Today, bodyWeight: 80m);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, ageGroups: MeetAgeGroups.Masters);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        ClubLifter row = page.Others.Single(l => l.AthleteSlug == lifter);
        row.Status.ShouldBe(ClubLifterStatus.Refused);
        row.SuggestedWeightCategoryId.ShouldBeNull();
        row.SuggestedFromMeetOn.ShouldBeNull();
    }

    [Fact]
    public async Task RequestableMeet_SuggestsTheClassOfTheLatestRecentResult()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string athlete = await CreateLongStandingLifterAsync(clubId);
        ClaimTestUser lifter = await CreateLinkedUserAsync(athlete);
        await CompeteAsync(athlete, StartOfPreviousYear, bodyWeight: 90m);
        int latest = await CompeteAsync(athlete, Today, bodyWeight: 80m);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        IReadOnlyList<RequestableMeet> meets = await ReadRequestableAsync(lifter.Client);

        // Assert
        RequestableMeet row = meets.Single(m => m.MeetSlug == meet);
        row.SuggestedWeightCategoryId.ShouldBe(await WeightCategoryIdAsync(latest));
        row.SuggestedFromMeetOn.ShouldBe(Today);
    }

    [Theory]
    [InlineData(NotCounted.Disqualified)]
    [InlineData(NotCounted.NoAttempts)]
    [InlineData(NotCounted.UnpublishedResults)]
    [InlineData(NotCounted.BeforePreviousYear)]
    [InlineData(NotCounted.FutureMeet)]
    public async Task RequestableMeet_SuggestsNothing_WhenTheOnlyResultDoesNotCount(NotCounted reason)
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string athlete = await CreateLongStandingLifterAsync(clubId);
        ClaimTestUser lifter = await CreateLinkedUserAsync(athlete);
        await CompeteNotCountedAsync(athlete, reason);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        IReadOnlyList<RequestableMeet> meets = await ReadRequestableAsync(lifter.Client);

        // Assert
        RequestableMeet row = meets.Single(m => m.MeetSlug == meet);
        row.Refusals.ShouldBeEmpty();
        row.SuggestedWeightCategoryId.ShouldBeNull();
        row.SuggestedFromMeetOn.ShouldBeNull();
    }

    [Fact]
    public async Task RequestableMeet_SuggestsNothing_WhenTheLifterIsRefused()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string athlete = await CreateLongStandingLifterAsync(clubId);
        ClaimTestUser lifter = await CreateLinkedUserAsync(athlete);
        await CompeteAsync(athlete, Today, bodyWeight: 80m);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, ageGroups: MeetAgeGroups.Masters);

        // Act
        IReadOnlyList<RequestableMeet> meets = await ReadRequestableAsync(lifter.Client);

        // Assert
        RequestableMeet row = meets.Single(m => m.MeetSlug == meet);
        row.Refusals.ShouldNotBeEmpty();
        row.SuggestedWeightCategoryId.ShouldBeNull();
        row.SuggestedFromMeetOn.ShouldBeNull();
    }

    [Fact]
    public async Task Check_SuggestsTheClassOfTheLatestRecentResult()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await CreateLongStandingLifterAsync(clubId);
        await CompeteAsync(lifter, StartOfPreviousYear, bodyWeight: 90m);
        int latest = await CompeteAsync(lifter, Today, bodyWeight: 80m);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        NominationCandidateCheck check = await NominationTestApi.CheckAsync(_admin, meet, lifter);

        // Assert
        check.SuggestedWeightCategoryId.ShouldBe(await WeightCategoryIdAsync(latest));
    }

    [Fact]
    public async Task Check_SuggestsTheLatestResultsClass_EvenWhenTheMeetDoesNotOfferIt()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await CreateLongStandingLifterAsync(clubId);
        int latest = await CompeteAsync(lifter, StartOfPreviousYear, bodyWeight: 70m, ageCategorySlug: "junior");
        string meet = await NominationTestApi.CreateMeetAsync(_admin, ageGroups: MeetAgeGroups.Open);

        // Act
        NominationCandidateCheck check = await NominationTestApi.CheckAsync(_admin, meet, lifter);

        // Assert
        int suggested = await WeightCategoryIdAsync(latest);
        check.SuggestedWeightCategoryId.ShouldBe(suggested);
        check.Options.SelectMany(o => o.WeightCategories).Select(w => w.WeightCategoryId).ShouldNotContain(suggested);
    }

    [Fact]
    public async Task Check_SuggestsNothing_WhenTheLifterHasNoRecentResult()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await CreateLongStandingLifterAsync(clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        NominationCandidateCheck check = await NominationTestApi.CheckAsync(_admin, meet, lifter);

        // Assert
        check.Options.ShouldNotBeEmpty();
        check.SuggestedWeightCategoryId.ShouldBeNull();
    }

    [Fact]
    public async Task Check_SuggestsNothing_WhenTheLifterIsRefused()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await CreateLongStandingLifterAsync(clubId);
        await CompeteAsync(lifter, Today, bodyWeight: 80m);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, ageGroups: MeetAgeGroups.Masters);

        // Act
        NominationCandidateCheck check = await NominationTestApi.CheckAsync(_admin, meet, lifter);

        // Assert
        check.Options.ShouldBeEmpty();
        check.SuggestedWeightCategoryId.ShouldBeNull();
    }

    [Fact]
    public async Task Check_SuggestsTheClass_ToALifterWhoNeedsTheBoardsExemption()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(
            _admin,
            clubId,
            dateOfBirth: new DateOnly(Today.Year - 22, 1, 1).AddDays(RandomNumberGenerator.GetInt32(0, 365)),
            clubStartDate: Today.AddDays(-5));
        int latest = await CompeteAsync(lifter, Today, bodyWeight: 80m);
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);

        // Act
        NominationCandidateCheck check = await NominationTestApi.CheckAsync(_admin, meet, lifter);

        // Assert
        check.NeedsBoardExemption.ShouldBeTrue();
        check.SuggestedWeightCategoryId.ShouldBe(await WeightCategoryIdAsync(latest));
    }

    private static async Task<IReadOnlyList<RequestableMeet>> ReadRequestableAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<RequestableMeet>>("/users/me/nominations/requestable", CancellationToken.None))!;

    private Task<int> CompeteNotCountedAsync(string lifter, NotCounted reason) => reason switch
    {
        NotCounted.Disqualified => CompeteAsync(lifter, Today, bodyWeight: 80m, disqualified: true),
        NotCounted.NoAttempts => CompeteAsync(lifter, Today, bodyWeight: 80m, withAttempts: false),
        NotCounted.UnpublishedResults => CompeteAsync(lifter, Today, bodyWeight: 80m, publishedResults: false),
        NotCounted.BeforePreviousYear => CompeteAsync(lifter, StartOfPreviousYear.AddDays(-1), bodyWeight: 80m),
        NotCounted.FutureMeet => CompeteAsync(lifter, Today.AddDays(1), bodyWeight: 80m),
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };

    // A lifter of the club since long before every meet the tests record results in. Age categories go by birth year,
    // so the day varies to keep the kennitölur of the lifters these tests create from colliding.
    private Task<string> CreateLongStandingLifterAsync(int clubId) =>
        NominationTestApi.CreateLifterAsync(
            _admin,
            clubId,
            dateOfBirth: new DateOnly(Today.Year - 22, 1, 1).AddDays(RandomNumberGenerator.GetInt32(0, 365)),
            clubStartDate: new DateOnly(Today.Year - 3, 1, 1));

    private Task<int> CompeteAsync(
        string athleteSlug,
        DateOnly meetOn,
        decimal bodyWeight,
        string? ageCategorySlug = null,
        bool disqualified = false,
        bool withAttempts = true,
        bool publishedResults = true) =>
        NominationTestApi.CompeteAsync(_admin, _channel, athleteSlug, meetOn, bodyWeight, ageCategorySlug, disqualified, withAttempts, publishedResults);

    private async Task<int> WeightCategoryIdAsync(int participationId)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await dbContext.Set<Participation>()
            .Where(p => p.ParticipationId == participationId)
            .Select(p => p.WeightCategoryId)
            .SingleAsync(CancellationToken.None);
    }

    private async Task<(int ClubId, ClaimTestUser ClubAdmin)> CreateClubWithAdminAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser clubAdmin = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);
        return (clubId, clubAdmin);
    }

    private async Task<ClaimTestUser> CreateLinkedUserAsync(string athleteSlug)
    {
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, athleteSlug);
        return user;
    }

    private async Task<ClaimTestUser> CreateUserAsync()
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(user);
        return user;
    }
}
