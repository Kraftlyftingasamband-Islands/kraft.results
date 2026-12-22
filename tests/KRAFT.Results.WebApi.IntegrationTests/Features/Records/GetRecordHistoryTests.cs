using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Records;

[Collection(nameof(GetRecordHistoryTestsCollection))]
public sealed class GetRecordHistoryTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string SquatPath = "/records/m/open/93-m/squat/history";
    private const string TestCreatedBy = "history-test";
    private const decimal LighterSameDateStandard = 140.0m;
    private const decimal HeavierSameDateStandard = 150.0m;
    private const decimal StandardWithLifterWeight = 222.5m;
    private const decimal EquippedStandardWeight = 220.0m;
    private const decimal HistoricalStandardWeight = 185.0m;
    private const decimal OldestSquatWeight = 180.0m;
    private const decimal MiddleSquatWeight = 195.0m;
    private const decimal CurrentSquatWeight = 210.0m;
    private const decimal BenchWeight = 100.0m;
    private const decimal DeadliftWeight = 200.0m;

    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _authorizedHttpClient = null!;
    private RecordComputationChannel _channel = null!;
    private string _athleteName = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_authorizedHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();

        string athleteSlug = await CreateAthleteAsync("HistA", "m", new DateOnly(1985, 7, 2));
        _athleteName = $"HistA{_suffix} Rc";

        // Three classic meets with increasing dates — each produces progressively higher squat records
        int meet1Id = await CreateMeetAndGetIdAsync(new DateOnly(2023, 6, 10), isRaw: true);
        int meet2Id = await CreateMeetAndGetIdAsync(new DateOnly(2024, 3, 15), isRaw: true);
        int meet3Id = await CreateMeetAndGetIdAsync(new DateOnly(2025, 3, 15), isRaw: true);

        // Meet 1: oldest squat record (180.0)
        int p1Id = await AddParticipantAsync(meet1Id, athleteSlug, 90.0m);
        _participations.Add((meet1Id, p1Id));
        await RecordAttemptAsync(meet1Id, p1Id, Discipline.Squat, 1, OldestSquatWeight);
        await RecordAttemptAsync(meet1Id, p1Id, Discipline.Bench, 1, BenchWeight);
        await RecordAttemptAsync(meet1Id, p1Id, Discipline.Deadlift, 1, DeadliftWeight);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Meet 2: middle squat record (195.0)
        int p2Id = await AddParticipantAsync(meet2Id, athleteSlug, 90.0m);
        _participations.Add((meet2Id, p2Id));
        await RecordAttemptAsync(meet2Id, p2Id, Discipline.Squat, 1, MiddleSquatWeight);
        await RecordAttemptAsync(meet2Id, p2Id, Discipline.Bench, 1, BenchWeight);
        await RecordAttemptAsync(meet2Id, p2Id, Discipline.Deadlift, 1, DeadliftWeight);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Meet 3: current squat record (210.0)
        int p3Id = await AddParticipantAsync(meet3Id, athleteSlug, 90.0m);
        _participations.Add((meet3Id, p3Id));
        await RecordAttemptAsync(meet3Id, p3Id, Discipline.Squat, 1, CurrentSquatWeight);
        await RecordAttemptAsync(meet3Id, p3Id, Discipline.Bench, 1, BenchWeight);
        await RecordAttemptAsync(meet3Id, p3Id, Discipline.Deadlift, 1, DeadliftWeight);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        await SeedStandardsAsync(p3Id);
    }

    public async ValueTask DisposeAsync()
    {
        await fixture.ExecuteSqlAsync($"DELETE FROM Records WHERE CreatedBy = {TestCreatedBy}");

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
    public async Task ReturnsSlotHistory_ByGenderAgeCategoryWeightClassAndLift()
    {
        // Act
        RecordHistoryResponse? history = await _httpClient.GetFromJsonAsync<RecordHistoryResponse>(
            SquatPath,
            CancellationToken.None);

        // Assert
        history.ShouldNotBeNull();
        history.Gender.ShouldBe("m");
        history.AgeCategory.ShouldBe("open");
        history.EquipmentType.ShouldBe("classic");
        history.Era.ShouldBeNull();
        history.WeightClass.ShouldBe(new RecordWeightClass("93-m", "93"));
        history.Lift.ShouldBe("squat");
        history.Entries.Select(e => e.Weight).ShouldBe([OldestSquatWeight, MiddleSquatWeight, CurrentSquatWeight]);
        history.Entries.Select(e => e.Gain).ShouldBe([null, MiddleSquatWeight - OldestSquatWeight, CurrentSquatWeight - MiddleSquatWeight]);
    }

    [Fact]
    public async Task ReturnsHeaviestRecord_AsCurrent()
    {
        // Act
        RecordHistoryResponse? history = await _httpClient.GetFromJsonAsync<RecordHistoryResponse>(
            SquatPath,
            CancellationToken.None);

        // Assert
        history.ShouldNotBeNull();
        history.Current.ShouldNotBeNull();
        history.Current.Weight.ShouldBe(CurrentSquatWeight);
        history.Current.Athlete.ShouldBe(_athleteName);
        history.Current.BodyWeight.ShouldBe(90.0m);
        history.Current.MeetSlug.ShouldNotBeNull();
        history.Entries.Count(e => e.IsCurrent).ShouldBe(1);
        history.Entries[^1].IsCurrent.ShouldBeTrue();
    }

    [Fact]
    public async Task ReturnsToday_FromTheServerClock()
    {
        // Arrange
        DateOnly before = DateOnly.FromDateTime(DateTime.UtcNow);

        // Act
        RecordHistoryResponse? history = await _httpClient.GetFromJsonAsync<RecordHistoryResponse>(
            SquatPath,
            CancellationToken.None);

        // Assert
        history.ShouldNotBeNull();
        history.Today.ShouldBeInRange(before, DateOnly.FromDateTime(DateTime.UtcNow));
    }

    [Fact]
    public async Task ReturnsNeighbouringWeightClasses_TheBoardShows()
    {
        // Act
        RecordHistoryResponse? history = await _httpClient.GetFromJsonAsync<RecordHistoryResponse>(
            SquatPath,
            CancellationToken.None);

        // Assert
        history.ShouldNotBeNull();
        history.PreviousWeightClass.ShouldBe(new RecordWeightClass("83-m", "83"));
        history.NextWeightClass.ShouldBeNull();
    }

    [Fact]
    public async Task TreatsCurrentEraSlug_AsTheCurrentEra()
    {
        // Act
        RecordHistoryResponse? history = await _httpClient.GetFromJsonAsync<RecordHistoryResponse>(
            $"{SquatPath}?era=current-era",
            CancellationToken.None);

        // Assert
        history.ShouldNotBeNull();
        history.Era.ShouldBeNull();
        history.Current.ShouldNotBeNull();
        history.Current.Weight.ShouldBe(CurrentSquatWeight);
    }

    [Fact]
    public async Task ReturnsOlderEraSlot_WithThatErasWeightClasses()
    {
        // Act
        RecordHistoryResponse? history = await _httpClient.GetFromJsonAsync<RecordHistoryResponse>(
            "/records/m/open/83-m/squat/history?equipmentType=equipped&era=historical-era",
            CancellationToken.None);

        // Assert
        history.ShouldNotBeNull();
        history.Era.ShouldBe("historical-era");
        history.NextWeightClass.ShouldBe(new RecordWeightClass("105-m", "105"));
        history.Current.ShouldNotBeNull();
        history.Current.Weight.ShouldBe(HistoricalStandardWeight);
    }

    [Fact]
    public async Task OrdersSameDateEntries_ByWeight()
    {
        // Act
        RecordHistoryResponse? history = await _httpClient.GetFromJsonAsync<RecordHistoryResponse>(
            "/records/m/open/83-m/deadlift/history",
            CancellationToken.None);

        // Assert
        history.ShouldNotBeNull();
        history.Entries.Select(e => e.Weight).ShouldBe([LighterSameDateStandard, HeavierSameDateStandard]);
        history.Entries.Select(e => e.Gain).ShouldBe([null, HeavierSameDateStandard - LighterSameDateStandard]);
    }

    [Fact]
    public async Task ReturnsLifter_ForStandardWithLifter()
    {
        // Act
        RecordHistoryResponse? history = await _httpClient.GetFromJsonAsync<RecordHistoryResponse>(
            "/records/m/open/93-m/deadlift-single/history",
            CancellationToken.None);

        // Assert
        history.ShouldNotBeNull();
        history.Lift.ShouldBe("deadlift-single");
        history.Current.ShouldNotBeNull();
        history.Current.IsStandard.ShouldBeTrue();
        history.Current.Weight.ShouldBe(StandardWithLifterWeight);
        history.Current.Athlete.ShouldBe(_athleteName);
    }

    [Fact]
    public async Task ReturnsStandardWithoutLifter_AsCurrent()
    {
        // Act
        RecordHistoryResponse? history = await _httpClient.GetFromJsonAsync<RecordHistoryResponse>(
            "/records/m/open/93-m/squat/history?equipmentType=equipped",
            CancellationToken.None);

        // Assert
        history.ShouldNotBeNull();
        history.Current.ShouldNotBeNull();
        history.Current.IsStandard.ShouldBeTrue();
        history.Current.Athlete.ShouldBeNull();
        history.Entries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ReturnsNoEntries_ForZeroKgStandard()
    {
        // Act
        RecordHistoryResponse? history = await _httpClient.GetFromJsonAsync<RecordHistoryResponse>(
            "/records/f/open/63-f/squat/history",
            CancellationToken.None);

        // Assert
        history.ShouldNotBeNull();
        history.Current.ShouldBeNull();
        history.Entries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("/records/m/open/999-m/squat/history")]
    [InlineData("/records/m/open/63-f/squat/history")]
    [InlineData("/records/m/open/74-m-jr/squat/history")]
    [InlineData("/records/m/open/93-m/squat/history?equipmentType=equipped&era=historical-era")]
    public async Task ReturnsNotFound_ForWeightClassTheBoardDoesNotShow(string path)
    {
        // Act
        HttpResponseMessage response = await _httpClient.GetAsync(path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Records.UnknownWeightCategory");
    }

    [Fact]
    public async Task ReturnsJuniorsOnlyWeightClass_OnJuniorBoard()
    {
        // Act
        HttpResponseMessage response = await _httpClient.GetAsync(
            "/records/m/junior/74-m-jr/squat/history",
            CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("snatch")]
    [InlineData("total-wilks")]
    public async Task ReturnsNotFound_ForUnknownLift(string lift)
    {
        // Act
        HttpResponseMessage response = await _httpClient.GetAsync(
            $"/records/m/open/93-m/{lift}/history",
            CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Records.UnknownLift");
    }

    [Theory]
    [InlineData("/records/x/open/93-m/squat/history", "Records.InvalidGender")]
    [InlineData("/records/m/kids/93-m/squat/history", "Records.InvalidAgeCategory")]
    [InlineData("/records/m/open/93-m/squat/history?equipmentType=raw", "Records.InvalidEquipmentType")]
    [InlineData("/records/m/open/93-m/squat/history?era=no-such-era", "Records.UnknownEra")]
    public async Task ReturnsBadRequest_ForInvalidBoard(string path, string code)
    {
        // Act
        HttpResponseMessage response = await _httpClient.GetAsync(path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe(code);
    }

    [Fact]
    public async Task ReturnsNotFound_ForRemovedRecordIdRoute()
    {
        // Act
        HttpResponseMessage response = await _httpClient.GetAsync("/records/1/history", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private async Task SeedStandardsAsync(int participationId)
    {
        // Standards have no write endpoint, so they are seeded with SQL.
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

        int deadliftAttemptId = await dbContext.Set<Attempt>()
            .Where(a => a.ParticipationId == participationId)
            .Where(a => a.Discipline == Discipline.Deadlift)
            .Select(a => a.AttemptId)
            .SingleAsync(CancellationToken.None);

        int era = TestSeedConstants.Era.CurrentId;
        int historicalEra = TestSeedConstants.Era.HistoricalId;
        int open = TestSeedConstants.AgeCategory.OpenId;
        int weight83 = TestSeedConstants.WeightCategory.Id83Kg;
        int weight93 = TestSeedConstants.WeightCategory.Id93Kg;
        int weight63 = TestSeedConstants.WeightCategory.Id63Kg;

        // The heavier standard is inserted first so that its RecordId is lower than the lighter one's.
        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES ({era}, {open}, {weight83}, 3, {HeavierSameDateStandard}, '2024-05-01', 1, NULL, 1, 1, {TestCreatedBy})
            """);
        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES ({era}, {open}, {weight83}, 3, {LighterSameDateStandard}, '2024-05-01', 1, NULL, 0, 1, {TestCreatedBy})
            """);
        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES ({era}, {open}, {weight93}, 6, {StandardWithLifterWeight}, '2024-05-01', 1, {deadliftAttemptId}, 1, 1, {TestCreatedBy})
            """);
        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES ({era}, {open}, {weight63}, 1, 0, '2022-01-01', 1, NULL, 1, 1, {TestCreatedBy})
            """);
        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES ({era}, {open}, {weight93}, 1, {EquippedStandardWeight}, '2020-01-01', 1, NULL, 1, 0, {TestCreatedBy})
            """);
        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES ({historicalEra}, {open}, {weight83}, 1, {HistoricalStandardWeight}, '2012-01-01', 1, NULL, 1, 0, {TestCreatedBy})
            """);
    }

    private async Task<string> CreateAthleteAsync(string prefix, string gender, DateOnly dateOfBirth)
    {
        string firstName = $"{prefix}{_suffix}";
        string lastName = "Rc";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithGender(gender)
            .WithDateOfBirth(dateOfBirth)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> CreateMeetAndGetIdAsync(DateOnly startDate, bool isRaw)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithIsRaw(isRaw)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? meetDetails = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{slug}", CancellationToken.None);

        return meetDetails!.MeetId;
    }

    private async Task<int> AddParticipantAsync(int meetId, string athleteSlug, decimal bodyWeight)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(bodyWeight)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);

        return result!.ParticipationId;
    }

    private async Task RecordAttemptAsync(
        int meetId,
        int participationId,
        Discipline discipline,
        int round,
        decimal weight)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/{round}",
            command,
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
    }
}
