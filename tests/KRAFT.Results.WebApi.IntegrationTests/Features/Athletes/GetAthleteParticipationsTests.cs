using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;
using KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;

[Collection(nameof(GetAthleteParticipationsTestsCollection))]
public sealed class GetAthleteParticipationsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int BenchpressMeetTypeId = 2;

    // Born 1990, so every lifter below resolves to the open age category only.
    private static readonly DateOnly OpenAthleteDob = new(1990, 6, 15);

    private static readonly DateOnly EquippedMeetDate = new(2025, 3, 15);
    private static readonly DateOnly ClassicMeetDate = new(2025, 2, 1);
    private static readonly DateOnly ClassicBenchMeetDate = new(2025, 4, 15);

    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _authorizedHttpClient = null!;
    private RecordComputationChannel _channel = null!;

    private string _holderSlug = string.Empty;
    private string _supersededSlug = string.Empty;
    private string _disqualifiedSlug = string.Empty;
    private string _pastEraSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_authorizedHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();

        await SeedHolderAsync();
        await SeedSupersededAsync();
        await SeedDisqualifiedAsync();
        await SeedPastEraAsync();
    }

    public async ValueTask DisposeAsync()
    {
        foreach ((int meetId, int participationId) in _participations)
        {
            await _authorizedHttpClient.DeleteAsync(
                $"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        await _channel.WaitUntilDrainedAsync(CancellationToken.None);

        foreach (string slug in _meetSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _httpClient.Dispose();
    }

    [Fact]
    public async Task IsClassic_FollowsMeetEquipment()
    {
        // Arrange

        // Act
        List<AthleteParticipation> participations = await GetParticipationsAsync(_holderSlug);

        // Assert
        participations.Single(p => p.Date == EquippedMeetDate).IsClassic.ShouldBeFalse();
        participations.Single(p => p.Date == ClassicMeetDate).IsClassic.ShouldBeTrue();
    }

    [Fact]
    public async Task AgeCategory_IsTheTranslatedLabelOfTheParticipationsAgeCategory()
    {
        // Arrange

        // Act
        List<AthleteParticipation> participations = await GetParticipationsAsync(_holderSlug);

        // Assert
        participations.ShouldAllBe(p => p.AgeCategory == "Opinn flokkur");
    }

    [Fact]
    public async Task WhenPowerliftingResultHoldsEveryRecordSlot_ListsTotalAndEachLiftOnce()
    {
        // Arrange
        // In a powerlifting meet the bench holds both the within-powerlifting slot and the
        // single-lift slot (likewise the deadlift); each discipline must still appear once.
        List<AthleteRecord> records = await GetRecordsAsync(_holderSlug);
        List<AthleteRecord> equippedBenchRecords = records
            .Where(r => !r.IsClassic && r.Type == Contracts.Constants.Bench)
            .ToList();
        equippedBenchRecords.ShouldContain(r => r.IsWithinPowerlifting);
        equippedBenchRecords.ShouldContain(r => r.IsStandaloneDiscipline);

        // Act
        List<AthleteParticipation> participations = await GetParticipationsAsync(_holderSlug);

        // Assert
        participations.Single(p => p.Date == EquippedMeetDate).CurrentRecordDisciplines
            .ShouldBe([Discipline.None, Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
    }

    [Fact]
    public async Task WhenSingleLiftMeetHoldsBenchRecord_ListsBench()
    {
        // Arrange

        // Act
        List<AthleteParticipation> participations = await GetParticipationsAsync(_holderSlug);

        // Assert
        participations.Single(p => p.Date == ClassicBenchMeetDate).CurrentRecordDisciplines
            .ShouldBe([Discipline.Bench]);
    }

    [Fact]
    public async Task WhenRecordsWereSuperseded_ListIsEmpty()
    {
        // Arrange

        // Act
        List<AthleteParticipation> participations = await GetParticipationsAsync(_supersededSlug);

        // Assert
        participations.ShouldHaveSingleItem().CurrentRecordDisciplines.ShouldBeEmpty();
    }

    [Fact]
    public async Task WhenRecordsBelongToPastEra_ListIsEmpty()
    {
        // Arrange

        // Act
        List<AthleteParticipation> participations = await GetParticipationsAsync(_pastEraSlug);

        // Assert
        participations.ShouldHaveSingleItem().CurrentRecordDisciplines.ShouldBeEmpty();
    }

    [Fact]
    public async Task WhenParticipationIsDisqualified_ListIsEmpty()
    {
        // Arrange

        // Act
        List<AthleteParticipation> participations = await GetParticipationsAsync(_disqualifiedSlug);

        // Assert
        AthleteParticipation participation = participations.ShouldHaveSingleItem();
        participation.IsDisqualified.ShouldBeTrue();
        participation.CurrentRecordDisciplines.ShouldBeEmpty();
    }

    [Fact]
    public async Task OrdersByMeetCategoryThenDateDescending()
    {
        // Arrange

        // Act
        List<AthleteParticipation> participations = await GetParticipationsAsync(_holderSlug);

        // Assert
        participations.Select(p => p.Date)
            .ShouldBe([EquippedMeetDate, ClassicMeetDate, ClassicBenchMeetDate]);
    }

    [Fact]
    public async Task BodyWeight_IsWithheldFromEveryone_BeforeTheSessionStarts()
    {
        // Arrange
        using HttpClient meetOperator = await SignedInOperatorAsync();
        (string _, List<LiveLifter> lifters) = await WeighedInMeetAsync(meetOperator);

        // Act
        decimal? anonymous = await SingleBodyWeightAsync(_httpClient, lifters[1]);
        decimal? admin = await SingleBodyWeightAsync(_authorizedHttpClient, lifters[1]);
        decimal? forOperator = await SingleBodyWeightAsync(meetOperator, lifters[1]);

        // Assert
        anonymous.ShouldBeNull();
        admin.ShouldBeNull();
        forOperator.ShouldBeNull();
    }

    [Fact]
    public async Task BodyWeight_IsPublic_OnceTheSessionHasStarted()
    {
        // Arrange
        using HttpClient meetOperator = await SignedInOperatorAsync();
        (string meet, List<LiveLifter> lifters) = await WeighedInMeetAsync(meetOperator);
        PlatformState state = (await meetOperator.GetFromJsonAsync<PlatformState>($"/meets/{meet}/platforms/1/", TestContext.Current.CancellationToken))!;
        LiftCommand command = new(lifters[0].ParticipationId, state.Position!.Discipline, state.Position.Round);

        // Act
        (await meetOperator.PostAsJsonAsync($"/meets/{meet}/platforms/1/bar-ready", command, TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();

        // Assert
        (await SingleBodyWeightAsync(_httpClient, lifters[1])).ShouldNotBeNull().ShouldBeGreaterThan(0m);
    }

    [Fact]
    public async Task BodyWeight_IsPublic_AfterTheMeetsLastDay()
    {
        // Arrange
        using HttpClient meetOperator = await SignedInOperatorAsync();
        (string meet, List<LiveLifter> lifters) = await WeighedInMeetAsync(meetOperator);

        // Act
        await NominationTestApi.MoveMeetAsync(_authorizedHttpClient, meet, startsInDays: -1);

        // Assert
        (await SingleBodyWeightAsync(_httpClient, lifters[1])).ShouldNotBeNull().ShouldBeGreaterThan(0m);
    }

    [Fact]
    public async Task BodyWeight_IsPublic_OnlyForMeetsWhereItMayBeShown()
    {
        // Arrange
        string lifter = await CreateAthleteAsync("PartNow");
        int finishedMeetId = await CreateMeetAndGetIdAsync(new DateOnly(2025, 5, 1), isRaw: true);
        int withAttemptMeetId = await CreateMeetAndGetIdAsync(NominationTestApi.Today.AddDays(1), isRaw: true);
        int upcomingMeetId = await CreateMeetAndGetIdAsync(NominationTestApi.Today.AddDays(2), isRaw: true);
        await AddParticipantAsync(finishedMeetId, lifter, 80.5m);
        int withAttemptId = await AddParticipantAsync(withAttemptMeetId, lifter, 81.5m);
        await AddParticipantAsync(upcomingMeetId, lifter, 82.5m);

        // Act
        await RecordAttemptAsync(withAttemptMeetId, withAttemptId, Discipline.Squat, 100m, good: false);

        // Assert
        List<AthleteParticipation> participations = await GetParticipationsAsync(lifter);
        participations.Select(p => p.BodyWeight).ShouldBe([null, 81.5m, 80.5m]);
    }

    private static async Task<decimal?> SingleBodyWeightAsync(HttpClient client, LiveLifter lifter)
    {
        List<AthleteParticipation>? participations = await client.GetFromJsonAsync<List<AthleteParticipation>>(
            $"/athletes/{lifter.Slug}/participations", TestContext.Current.CancellationToken);

        return participations.ShouldNotBeNull().ShouldHaveSingleItem().BodyWeight;
    }

    private async Task<HttpClient> SignedInOperatorAsync()
    {
        HttpClient client = fixture.Factory!.CreateClient();
        await PreparationTestApi.SignInAsOperatorAsync(client);
        return client;
    }

    // A meet ongoing today with two lifters of one session weighed in; the first is called first.
    private Task<(string Meet, List<LiveLifter> Lifters)> WeighedInMeetAsync(HttpClient meetOperator) =>
        LivePlatformTestApi.RunningMeetAsync(_authorizedHttpClient, meetOperator, [[100m, 60m, 120m], [110m, 65m, 130m]], groups: 1);

    // Holds every equipped open 83 kg slot, the classic powerlifting slots except the
    // classic single-lift bench, and that single-lift bench slot from a bench-only meet.
    private async Task SeedHolderAsync()
    {
        _holderSlug = await CreateAthleteAsync("PartHold");

        int equippedMeetId = await CreateMeetAndGetIdAsync(EquippedMeetDate, isRaw: false);
        int classicMeetId = await CreateMeetAndGetIdAsync(ClassicMeetDate, isRaw: true);
        int classicBenchMeetId = await CreateMeetAndGetIdAsync(
            ClassicBenchMeetDate, isRaw: true, meetTypeId: BenchpressMeetTypeId);

        await AddLiftsAsync(equippedMeetId, _holderSlug, 80.5m, 200.0m, 130.0m, 250.0m);
        await AddLiftsAsync(classicMeetId, _holderSlug, 80.5m, 100.0m, 80.0m, 150.0m);

        int benchParticipationId = await AddParticipantAsync(classicBenchMeetId, _holderSlug, 80.5m);
        await RecordAttemptAsync(classicBenchMeetId, benchParticipationId, Discipline.Bench, 120.0m, good: true);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    // A later lifter in the same 93 kg slots beats every lift and the total.
    private async Task SeedSupersededAsync()
    {
        _supersededSlug = await CreateAthleteAsync("PartSup");
        string breakerSlug = await CreateAthleteAsync("PartBreak");

        int firstMeetId = await CreateMeetAndGetIdAsync(new DateOnly(2025, 3, 1), isRaw: false);
        int laterMeetId = await CreateMeetAndGetIdAsync(new DateOnly(2025, 6, 1), isRaw: false);

        await AddLiftsAsync(firstMeetId, _supersededSlug, 90.0m, 150.0m, 100.0m, 180.0m);
        await AddLiftsAsync(laterMeetId, breakerSlug, 90.0m, 160.0m, 110.0m, 190.0m);
    }

    // No good bench means the participation is bombed out despite its uncontested good squat.
    private async Task SeedDisqualifiedAsync()
    {
        _disqualifiedSlug = await CreateAthleteAsync("PartDq");

        int meetId = await CreateMeetAndGetIdAsync(new DateOnly(2025, 3, 1), isRaw: true);

        int participationId = await AddParticipantAsync(meetId, _disqualifiedSlug, 90.0m);
        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, 250.0m, good: true);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, 150.0m, good: false);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    // The only lifter in the historical era's 105 kg slots, so its records stay current there.
    private async Task SeedPastEraAsync()
    {
        _pastEraSlug = await CreateAthleteAsync("PartPast");

        int meetId = await CreateMeetAndGetIdAsync(new DateOnly(2015, 3, 1), isRaw: false);

        await AddLiftsAsync(meetId, _pastEraSlug, 100.0m, 150.0m, 100.0m, 180.0m);
    }

    private async Task AddLiftsAsync(
        int meetId,
        string athleteSlug,
        decimal bodyWeight,
        decimal squat,
        decimal bench,
        decimal deadlift)
    {
        int participationId = await AddParticipantAsync(meetId, athleteSlug, bodyWeight);
        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, squat, good: true);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, bench, good: true);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, deadlift, good: true);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task<List<AthleteParticipation>> GetParticipationsAsync(string athleteSlug)
    {
        List<AthleteParticipation>? participations = await _httpClient.GetFromJsonAsync<List<AthleteParticipation>>(
            $"/athletes/{athleteSlug}/participations",
            TestContext.Current.CancellationToken);

        return participations.ShouldNotBeNull();
    }

    private async Task<List<AthleteRecord>> GetRecordsAsync(string athleteSlug)
    {
        List<AthleteRecord>? records = await _httpClient.GetFromJsonAsync<List<AthleteRecord>>(
            $"/athletes/{athleteSlug}/records",
            TestContext.Current.CancellationToken);

        return records.ShouldNotBeNull();
    }

    private async Task<string> CreateAthleteAsync(string prefix)
    {
        string firstName = $"{prefix}{_suffix}";
        string lastName = "Part";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithGender("m")
            .WithDateOfBirth(OpenAthleteDob)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/athletes", command, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> CreateMeetAndGetIdAsync(DateOnly startDate, bool isRaw, int? meetTypeId = null)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithIsRaw(isRaw)
            .WithMeetTypeId(meetTypeId)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/meets", command, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? meetDetails = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{slug}", TestContext.Current.CancellationToken);

        return meetDetails!.MeetId;
    }

    private async Task<int> AddParticipantAsync(int meetId, string athleteSlug, decimal bodyWeight)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(bodyWeight)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", command, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(TestContext.Current.CancellationToken);

        int participationId = result!.ParticipationId;
        _participations.Add((meetId, participationId));
        return participationId;
    }

    private async Task RecordAttemptAsync(
        int meetId,
        int participationId,
        Discipline discipline,
        decimal weight,
        bool good)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .WithGood(good)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
    }
}
