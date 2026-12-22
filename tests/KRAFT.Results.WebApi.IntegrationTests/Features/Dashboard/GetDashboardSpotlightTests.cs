using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Dashboard;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Dashboard;

// The spotlight is the newest eligible meet in the whole database, so these tests run in
// their own collection (own database) where no other test class seeds recent meets.
[Collection(nameof(GetDashboardSpotlightTestsCollection))]
public sealed class GetDashboardSpotlightTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/dashboard";
    private const string MeetsPath = "/meets";
    private const string AthletesPath = "/athletes";
    private const int PowerliftingMeetTypeId = 1;
    private const int DeadliftMeetTypeId = 3;

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private readonly HttpClient _client = fixture.Factory!.CreateClient();
    private readonly HttpClient _authorizedClient = fixture.CreateAuthorizedHttpClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _bannedAthleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _recordClient = null!;
    private RecordComputationChannel _channel = null!;
    private RecordHoldersScenario _scenario = null!;

    ValueTask IAsyncLifetime.InitializeAsync()
    {
        (_recordClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();
        return ValueTask.CompletedTask;
    }

    async ValueTask IAsyncDisposable.DisposeAsync()
    {
        foreach (string slug in _bannedAthleteSlugs)
        {
            await fixture.ExecuteSqlAsync(
                $"DELETE FROM Bans WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {slug})");
        }

        foreach ((int meetId, int participationId) in _participations)
        {
            await _recordClient.DeleteAsync(
                $"{MeetsPath}/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        await _channel.WaitUntilDrainedAsync(CancellationToken.None);

        foreach (string slug in _meetSlugs)
        {
            await _authorizedClient.DeleteAsync($"{MeetsPath}/{slug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _authorizedClient.DeleteAsync($"{AthletesPath}/{slug}", CancellationToken.None);
        }

        _client.Dispose();
        _authorizedClient.Dispose();
        _recordClient.Dispose();
    }

    [Fact]
    public async Task Spotlight_IsNewestEligibleMeet()
    {
        // Arrange
        Meet older = await CreateMeetAsync(Today.AddDays(-2));
        await RecordSquatAsync(older, Constants.TestAthleteSlug);
        Meet newer = await CreateMeetAsync(Today.AddDays(-1));
        await RecordSquatAsync(newer, Constants.TestAthleteSlug);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        dashboard.Spotlight.ShouldNotBeNull().Meet.Slug.ShouldBe(newer.Slug);
    }

    [Fact]
    public async Task Spotlight_SkipsMeetWithoutAttempts()
    {
        // Arrange
        Meet eligible = await CreateMeetAsync(Today.AddDays(-1));
        await RecordSquatAsync(eligible, Constants.TestAthleteSlug);
        Meet attemptless = await CreateMeetAsync(Today);
        await AddParticipantAsync(attemptless, Constants.TestAthleteSlug, 80.5m);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        dashboard.Spotlight.ShouldNotBeNull().Meet.Slug.ShouldBe(eligible.Slug);
    }

    [Fact]
    public async Task Spotlight_WhenEveryAttemptIsNoGood_MeetStillQualifies()
    {
        // Arrange
        Meet older = await CreateMeetAsync(Today.AddDays(-1));
        await RecordSquatAsync(older, Constants.TestAthleteSlug);
        Meet allNoGood = await CreateMeetAsync(Today);
        int participationId = await AddParticipantAsync(allNoGood, Constants.TestAthleteSlug, 80.5m);
        await RecordAttemptAsync(allNoGood, participationId, Discipline.Squat, 100m, good: false);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        dashboard.Spotlight.ShouldNotBeNull().Meet.Slug.ShouldBe(allNoGood.Slug);
    }

    [Fact]
    public async Task Spotlight_DoesNotPickUpcomingMeet()
    {
        // Arrange
        Meet past = await CreateMeetAsync(Today);
        await RecordSquatAsync(past, Constants.TestAthleteSlug);
        Meet upcoming = await CreateMeetAsync(Today.AddDays(30));
        await RecordSquatAsync(upcoming, Constants.TestAthleteSlug);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        dashboard.Spotlight.ShouldNotBeNull().Meet.Slug.ShouldBe(past.Slug);
        dashboard.PreviousMeets.ShouldNotContain(m => m.Slug == upcoming.Slug);
    }

    [Fact]
    public async Task PreviousMeets_AreTheNextThreeEligibleMeetsAfterTheSpotlight()
    {
        // Arrange
        List<Meet> meets = [];
        for (int daysAgo = 5; daysAgo >= 1; daysAgo--)
        {
            Meet meet = await CreateMeetAsync(Today.AddDays(-daysAgo));
            await RecordSquatAsync(meet, Constants.TestAthleteSlug);
            meets.Add(meet);
        }

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        dashboard.Spotlight.ShouldNotBeNull().Meet.Slug.ShouldBe(meets[4].Slug);
        dashboard.PreviousMeets
            .Select(m => m.Slug)
            .ShouldBe([meets[3].Slug, meets[2].Slug, meets[1].Slug]);
    }

    [Fact]
    public async Task WhenTwoMeetsShareStartDate_HigherMeetIdComesFirst()
    {
        // Arrange
        Meet first = await CreateMeetAsync(Today);
        await RecordSquatAsync(first, Constants.TestAthleteSlug);
        Meet second = await CreateMeetAsync(Today);
        await RecordSquatAsync(second, Constants.TestAthleteSlug);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        second.MeetId.ShouldBeGreaterThan(first.MeetId);
        dashboard.Spotlight.ShouldNotBeNull().Meet.Slug.ShouldBe(second.Slug);
        dashboard.PreviousMeets[0].Slug.ShouldBe(first.Slug);
    }

    [Fact]
    public async Task BestLifter_IsParticipationWithHighestIpfPointsPerGender()
    {
        // Arrange
        Meet meet = await CreateMeetAsync(Today);
        string weaker = await CreateAthleteAsync("Weak", "m", new DateOnly(1995, 1, 1));
        string stronger = await CreateAthleteAsync("Strong", "m", new DateOnly(1995, 1, 1));
        string woman = await CreateAthleteAsync("Woman", "f", new DateOnly(1995, 1, 1));
        await LiftPowerliftingAsync(meet, weaker, 80m, 100m, 100m, 100m);
        await LiftPowerliftingAsync(meet, stronger, 80m, 150m, 100m, 150m);
        await LiftPowerliftingAsync(meet, woman, 60m, 100m, 50m, 100m);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        List<MeetParticipation> participations = await GetParticipationsAsync(meet);
        DashboardSpotlight spotlight = dashboard.Spotlight.ShouldNotBeNull();
        DashboardBestLifter men = spotlight.BestLifterMen.ShouldNotBeNull();
        DashboardBestLifter women = spotlight.BestLifterWomen.ShouldNotBeNull();
        men.ShouldSatisfyAllConditions(
            () => men.AthleteSlug.ShouldBe(stronger),
            () => men.AthleteName.ShouldBe($"Strong{_suffix} Lifter"),
            () => men.WeightCategory.ShouldBe("83"),
            () => men.AgeCategory.ShouldBe("Opinn flokkur"),
            () => men.IpfPoints.ShouldBe(participations.Single(p => p.AthleteSlug == stronger).IpfPoints));
        women.ShouldSatisfyAllConditions(
            () => women.AthleteSlug.ShouldBe(woman),
            () => women.WeightCategory.ShouldBe("63"),
            () => women.IpfPoints.ShouldBe(participations.Single(p => p.AthleteSlug == woman).IpfPoints));
    }

    [Fact]
    public async Task BestLifter_ExcludesDisqualifiedParticipation()
    {
        // Arrange — the banned lifter keeps his Total but is disqualified.
        Meet meet = await CreateMeetAsync(Today);
        string banned = await CreateAthleteAsync("Banned", "m", new DateOnly(1995, 1, 1));
        await BanAsync(banned, Today.AddDays(-10), Today.AddDays(10));
        await LiftPowerliftingAsync(meet, banned, 80m, 200m, 150m, 250m);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        List<MeetParticipation> participations = await GetParticipationsAsync(meet);
        MeetParticipation bannedParticipation = participations.Single(p => p.AthleteSlug == banned);
        bannedParticipation.Disqualified.ShouldBeTrue();
        bannedParticipation.Total.ShouldBeGreaterThan(0m);
        dashboard.Spotlight.ShouldNotBeNull().BestLifterMen.ShouldBeNull();
    }

    [Fact]
    public async Task BestLifter_ExcludesParticipationWithZeroTotal()
    {
        // Arrange — a registered lifter without attempts is not disqualified and has Total 0.
        Meet meet = await CreateMeetAsync(Today);
        string man = await CreateAthleteAsync("Man", "m", new DateOnly(1995, 1, 1));
        string woman = await CreateAthleteAsync("NoLift", "f", new DateOnly(1995, 1, 1));
        await LiftPowerliftingAsync(meet, man, 80m, 100m, 100m, 100m);
        await AddParticipantAsync(meet, woman, 60m);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        DashboardSpotlight spotlight = dashboard.Spotlight.ShouldNotBeNull();
        spotlight.BestLifterMen.ShouldNotBeNull().AthleteSlug.ShouldBe(man);
        spotlight.BestLifterWomen.ShouldBeNull();
    }

    [Fact]
    public async Task BestLifter_WhenPointsTie_LowerBodyWeightWins()
    {
        // Arrange — a deadlift meet scores 0 IPF points for everyone, so body weight decides.
        Meet meet = await CreateMeetAsync(Today, DeadliftMeetTypeId);
        string heavier = await CreateAthleteAsync("Heavy", "m", new DateOnly(1995, 1, 1));
        string lighter = await CreateAthleteAsync("Light", "m", new DateOnly(1995, 1, 1));
        int heavierId = await AddParticipantAsync(meet, heavier, 82m);
        await RecordAttemptAsync(meet, heavierId, Discipline.Deadlift, 250m, good: true);
        int lighterId = await AddParticipantAsync(meet, lighter, 78m);
        await RecordAttemptAsync(meet, lighterId, Discipline.Deadlift, 200m, good: true);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        DashboardBestLifter men = dashboard.Spotlight.ShouldNotBeNull().BestLifterMen.ShouldNotBeNull();
        men.AthleteSlug.ShouldBe(lighter);
        men.IpfPoints.ShouldBe(0m);
    }

    [Fact]
    public async Task BestLifter_WhenPointsAndBodyWeightTie_LowerParticipationIdWins()
    {
        // Arrange
        Meet meet = await CreateMeetAsync(Today);
        string first = await CreateAthleteAsync("First", "m", new DateOnly(1995, 1, 1));
        string second = await CreateAthleteAsync("Second", "m", new DateOnly(1995, 1, 1));
        await LiftPowerliftingAsync(meet, first, 80m, 100m, 100m, 100m);
        await LiftPowerliftingAsync(meet, second, 80m, 100m, 100m, 100m);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        dashboard.Spotlight.ShouldNotBeNull().BestLifterMen.ShouldNotBeNull().AthleteSlug.ShouldBe(first);
    }

    [Fact]
    public async Task PointsRank_RankOneOfEachGenderIsTheBestLifter()
    {
        // Arrange
        Meet meet = await CreateMeetAsync(Today);
        string weaker = await CreateAthleteAsync("Weak", "m", new DateOnly(1995, 1, 1));
        string stronger = await CreateAthleteAsync("Strong", "m", new DateOnly(1995, 1, 1));
        string woman = await CreateAthleteAsync("Woman", "f", new DateOnly(1995, 1, 1));
        string otherWoman = await CreateAthleteAsync("Other", "f", new DateOnly(1995, 1, 1));
        await LiftPowerliftingAsync(meet, weaker, 80m, 100m, 100m, 100m);
        await LiftPowerliftingAsync(meet, stronger, 80m, 150m, 100m, 150m);
        await LiftPowerliftingAsync(meet, woman, 60m, 100m, 50m, 100m);
        await LiftPowerliftingAsync(meet, otherWoman, 60m, 80m, 40m, 80m);

        // Act
        List<MeetParticipation> participations = await GetParticipationsAsync(meet);

        // Assert
        DashboardSpotlight spotlight = (await GetDashboardAsync()).Spotlight.ShouldNotBeNull();
        participations.ShouldSatisfyAllConditions(
            () => participations.Single(p => p.Gender == "Karlar" && p.PointsRank == 1).AthleteSlug
                .ShouldBe(spotlight.BestLifterMen.ShouldNotBeNull().AthleteSlug),
            () => participations.Single(p => p.Gender == "Konur" && p.PointsRank == 1).AthleteSlug
                .ShouldBe(spotlight.BestLifterWomen.ShouldNotBeNull().AthleteSlug),
            () => participations.Single(p => p.AthleteSlug == weaker).PointsRank.ShouldBe(2),
            () => participations.Single(p => p.AthleteSlug == otherWoman).PointsRank.ShouldBe(2));
    }

    [Fact]
    public async Task PointsRank_WhenPointsTie_LowerBodyWeightRanksFirstAsOnTheDashboard()
    {
        // Arrange — a deadlift meet scores 0 IPF points for everyone, so body weight decides.
        Meet meet = await CreateMeetAsync(Today, DeadliftMeetTypeId);
        string heavier = await CreateAthleteAsync("Heavy", "m", new DateOnly(1995, 1, 1));
        string lighter = await CreateAthleteAsync("Light", "m", new DateOnly(1995, 1, 1));
        int heavierId = await AddParticipantAsync(meet, heavier, 82m);
        await RecordAttemptAsync(meet, heavierId, Discipline.Deadlift, 250m, good: true);
        int lighterId = await AddParticipantAsync(meet, lighter, 78m);
        await RecordAttemptAsync(meet, lighterId, Discipline.Deadlift, 200m, good: true);

        // Act
        List<MeetParticipation> participations = await GetParticipationsAsync(meet);

        // Assert
        DashboardBestLifter men = (await GetDashboardAsync()).Spotlight.ShouldNotBeNull().BestLifterMen.ShouldNotBeNull();
        participations.ShouldSatisfyAllConditions(
            () => participations.Single(p => p.PointsRank == 1).AthleteSlug.ShouldBe(men.AthleteSlug),
            () => participations.Single(p => p.AthleteSlug == lighter).PointsRank.ShouldBe(1),
            () => participations.Single(p => p.AthleteSlug == heavier).PointsRank.ShouldBe(2));
    }

    [Fact]
    public async Task PointsRank_IsNullForDisqualifiedAndZeroTotalParticipations()
    {
        // Arrange — the banned lifter keeps his Total but is disqualified; the other has no attempts.
        Meet meet = await CreateMeetAsync(Today);
        string man = await CreateAthleteAsync("Ranked", "m", new DateOnly(1995, 1, 1));
        string banned = await CreateAthleteAsync("Banned", "m", new DateOnly(1995, 1, 1));
        string noLift = await CreateAthleteAsync("NoLift", "m", new DateOnly(1995, 1, 1));
        await BanAsync(banned, Today.AddDays(-10), Today.AddDays(10));
        await LiftPowerliftingAsync(meet, man, 80m, 100m, 100m, 100m);
        await LiftPowerliftingAsync(meet, banned, 80m, 200m, 150m, 250m);
        await AddParticipantAsync(meet, noLift, 80m);

        // Act
        List<MeetParticipation> participations = await GetParticipationsAsync(meet);

        // Assert
        participations.ShouldSatisfyAllConditions(
            () => participations.Single(p => p.AthleteSlug == man).PointsRank.ShouldBe(1),
            () => participations.Single(p => p.AthleteSlug == banned).PointsRank.ShouldBeNull(),
            () => participations.Single(p => p.AthleteSlug == noLift).PointsRank.ShouldBeNull());
    }

    [Fact]
    public async Task BestLifter_WhenMeetHasOneGender_OtherSideIsNull()
    {
        // Arrange
        Meet meet = await CreateMeetAsync(Today);
        string man = await CreateAthleteAsync("Solo", "m", new DateOnly(1995, 1, 1));
        await LiftPowerliftingAsync(meet, man, 80m, 100m, 100m, 100m);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        DashboardSpotlight spotlight = dashboard.Spotlight.ShouldNotBeNull();
        spotlight.BestLifterMen.ShouldNotBeNull().AthleteSlug.ShouldBe(man);
        spotlight.BestLifterWomen.ShouldBeNull();
    }

    [Fact]
    public async Task BestLifter_AgeCategoryIsTranslatedToIcelandicLabel()
    {
        // Arrange — IPF age 46 (meet year minus birth year) is masters1.
        Meet meet = await CreateMeetAsync(Today);
        string masters = await CreateAthleteAsync("Masters", "m", new DateOnly(Today.Year - 46, 1, 1));
        await LiftPowerliftingAsync(meet, masters, 80m, 100m, 100m, 100m);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        dashboard.Spotlight.ShouldNotBeNull().BestLifterMen.ShouldNotBeNull().AgeCategory.ShouldBe("Öldungaflokkur 1");
    }

    [Fact]
    public async Task RecordHolders_GroupsRecordsByAthlete()
    {
        // Arrange
        Meet meet = await SeedRecordHoldersScenarioAsync();

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert — the masters lifter holds masters1 and open records but counts once.
        List<MeetRecordEntry> meetRecords = await GetMeetRecordsAsync(meet);
        DashboardSpotlight spotlight = dashboard.Spotlight.ShouldNotBeNull();
        spotlight.Meet.Slug.ShouldBe(meet.Slug);
        meetRecords.Select(r => r.AthleteSlug).Distinct().Count().ShouldBe(4);
        spotlight.RecordHolderCount.ShouldBe(4);
        spotlight.RecordHolders.Count(h => h.AthleteSlug == _scenario.Masters).ShouldBe(1);
    }

    [Fact]
    public async Task RecordHolders_FoldSingleLiftCategoryIntoBaseLift()
    {
        // Arrange
        await SeedRecordHoldersScenarioAsync();

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        DashboardRecordHolder masters = dashboard.Spotlight.ShouldNotBeNull().RecordHolders
            .Single(h => h.AthleteSlug == _scenario.Masters);
        masters.Lifts.ShouldBe([KRAFT.Results.Contracts.Constants.Squat, KRAFT.Results.Contracts.Constants.Bench, KRAFT.Results.Contracts.Constants.Deadlift, KRAFT.Results.Contracts.Constants.Total]);
        masters.AthleteName.ShouldBe($"B{_suffix} Holder");
    }

    [Fact]
    public async Task RecordHolders_AreOrderedByLiftCountThenName_AndCappedAtThree()
    {
        // Arrange — the bench-only holder sorts first by name but holds the fewest lifts.
        await SeedRecordHoldersScenarioAsync();

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        DashboardSpotlight spotlight = dashboard.Spotlight.ShouldNotBeNull();
        spotlight.RecordHolderCount.ShouldBe(4);
        spotlight.RecordHolders
            .Select(h => h.AthleteSlug)
            .ShouldBe([_scenario.Masters, _scenario.Open93, _scenario.MastersWoman]);
    }

    [Fact]
    public async Task RecordHolders_WhenMeetHasNoRecords_CountIsZeroAndListIsEmpty()
    {
        // Arrange
        Meet meet = await CreateMeetAsync(Today, recordsPossible: false);
        string man = await CreateAthleteAsync("NoRec", "m", new DateOnly(1995, 1, 1));
        await LiftPowerliftingAsync(meet, man, 80m, 100m, 100m, 100m);

        // Act
        DashboardSummary dashboard = await GetDashboardAsync();

        // Assert
        DashboardSpotlight spotlight = dashboard.Spotlight.ShouldNotBeNull();
        spotlight.Meet.Slug.ShouldBe(meet.Slug);
        spotlight.RecordHolderCount.ShouldBe(0);
        spotlight.RecordHolders.ShouldBeEmpty();
    }

    // An earlier meet sets high open records for women in 63 kg, so at the spotlight meet:
    // A (woman, open) beats only the bench record → 1 lift;
    // B (man, masters1, 83 kg) sets every lift in masters1 and open → 4 lifts;
    // C (man, open, 93 kg) sets every lift → 4 lifts;
    // E (woman, masters1) sets every lift in masters1 only → 4 lifts.
    private async Task<Meet> SeedRecordHoldersScenarioAsync()
    {
        DateOnly openDob = new(1995, 1, 1);
        DateOnly mastersDob = new(Today.Year - 46, 1, 1);

        Meet earlier = await CreateMeetAsync(Today.AddDays(-30));
        string earlierWoman = await CreateAthleteAsync("Z", "f", openDob, "Holder");
        await LiftPowerliftingAsync(earlier, earlierWoman, 60m, 200m, 50m, 200m);

        Meet meet = await CreateMeetAsync(Today);
        string benchOnly = await CreateAthleteAsync("A", "f", openDob, "Holder");
        string masters = await CreateAthleteAsync("B", "m", mastersDob, "Holder");
        string open93 = await CreateAthleteAsync("C", "m", openDob, "Holder");
        string mastersWoman = await CreateAthleteAsync("E", "f", mastersDob, "Holder");

        await LiftPowerliftingAsync(meet, benchOnly, 60m, 100m, 60m, 100m);
        await LiftPowerliftingAsync(meet, masters, 80m, 200m, 150m, 250m);
        await LiftPowerliftingAsync(meet, open93, 90m, 200m, 150m, 250m);
        await LiftPowerliftingAsync(meet, mastersWoman, 60m, 100m, 40m, 100m);

        _scenario = new RecordHoldersScenario(benchOnly, masters, open93, mastersWoman);
        return meet;
    }

    private async Task<DashboardSummary> GetDashboardAsync()
    {
        DashboardSummary? result = await _client.GetFromJsonAsync<DashboardSummary>(Path, CancellationToken.None);
        return result.ShouldNotBeNull();
    }

    private async Task<List<MeetParticipation>> GetParticipationsAsync(Meet meet)
    {
        List<MeetParticipation>? result = await _client.GetFromJsonAsync<List<MeetParticipation>>(
            $"{MeetsPath}/{meet.Slug}/participations", CancellationToken.None);
        return result.ShouldNotBeNull();
    }

    private async Task<List<MeetRecordEntry>> GetMeetRecordsAsync(Meet meet)
    {
        List<MeetRecordEntry>? result = await _client.GetFromJsonAsync<List<MeetRecordEntry>>(
            $"{MeetsPath}/{meet.Slug}/records", CancellationToken.None);
        return result.ShouldNotBeNull();
    }

    private async Task<string> CreateAthleteAsync(string firstNamePrefix, string gender, DateOnly dateOfBirth, string lastName = "Lifter")
    {
        string firstName = $"{firstNamePrefix}{_suffix}";
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithGender(gender)
            .WithDateOfBirth(dateOfBirth)
            .Build();

        HttpResponseMessage response = await _authorizedClient.PostAsJsonAsync(AthletesPath, command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task BanAsync(string athleteSlug, DateOnly fromDate, DateOnly toDate)
    {
        _bannedAthleteSlugs.Add(athleteSlug);
        DateTime from = fromDate.ToDateTime(TimeOnly.MinValue);
        DateTime to = toDate.ToDateTime(TimeOnly.MinValue);
        await fixture.ExecuteSqlAsync(
            $"INSERT INTO Bans (AthleteId, FromDate, ToDate) VALUES ((SELECT AthleteId FROM Athletes WHERE Slug = {athleteSlug}), {from}, {to})");
    }

    private async Task<Meet> CreateMeetAsync(DateOnly startDate, int meetTypeId = PowerliftingMeetTypeId, bool recordsPossible = true)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithMeetTypeId(meetTypeId)
            .WithIsRaw(true)
            .WithPublishedResults(true)
            .WithPublishedInCalendar(false)
            .WithRecordsPossible(recordsPossible)
            .Build();

        HttpResponseMessage response = await _authorizedClient.PostAsJsonAsync(MeetsPath, command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _authorizedClient.GetFromJsonAsync<MeetDetails>(
            $"{MeetsPath}/{slug}", CancellationToken.None);
        return new Meet(slug, details!.MeetId);
    }

    private async Task<int> AddParticipantAsync(Meet meet, string athleteSlug, decimal bodyWeight)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(bodyWeight)
            .Build();

        HttpResponseMessage response = await _recordClient.PostAsJsonAsync(
            $"{MeetsPath}/{meet.MeetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = result!.ParticipationId;
        _participations.Add((meet.MeetId, participationId));
        return participationId;
    }

    private async Task RecordAttemptAsync(Meet meet, int participationId, Discipline discipline, decimal weight, bool good)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .WithGood(good)
            .Build();

        HttpResponseMessage response = await _recordClient.PutAsJsonAsync(
            $"{MeetsPath}/{meet.MeetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task RecordSquatAsync(Meet meet, string athleteSlug)
    {
        int participationId = await AddParticipantAsync(meet, athleteSlug, 80.5m);
        await RecordAttemptAsync(meet, participationId, Discipline.Squat, 100m, good: true);
    }

    private async Task LiftPowerliftingAsync(
        Meet meet, string athleteSlug, decimal bodyWeight, decimal squat, decimal bench, decimal deadlift)
    {
        int participationId = await AddParticipantAsync(meet, athleteSlug, bodyWeight);
        await RecordAttemptAsync(meet, participationId, Discipline.Squat, squat, good: true);
        await RecordAttemptAsync(meet, participationId, Discipline.Bench, bench, good: true);
        await RecordAttemptAsync(meet, participationId, Discipline.Deadlift, deadlift, good: true);
    }

    private sealed record Meet(string Slug, int MeetId);

    private sealed record RecordHoldersScenario(string BenchOnly, string Masters, string Open93, string MastersWoman);
}
