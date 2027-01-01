using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Channels;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Eras;
using KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Shouldly;

using RecordEntity = KRAFT.Results.WebApi.Features.Records.Record;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Records;

[Collection(nameof(RecordStandardsTestsCollection))]
public sealed class RecordStandardsTests(CollectionFixture fixture, SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string Path = "/records/standards";
    private const string OpenClassicMen = "gender=m&ageCategory=open&equipmentType=classic";
    private const string Class83 = "83-m";
    private const string Class93 = "93-m";

    private static readonly DateOnly CurrentEraStart = new(2019, 1, 1);

    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _client = null!;
    private RecordComputationChannel _channel = null!;

    public ValueTask InitializeAsync()
    {
        (_client, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _channel.WaitUntilDrainedAsync(CancellationToken.None);
        await fixture.ExecuteSqlAsync($"DELETE FROM Records WHERE IsStandard = 1");

        foreach ((int meetId, int participationId) in _participations)
        {
            await _client.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        await _channel.WaitUntilDrainedAsync(CancellationToken.None);

        foreach (string slug in _meetSlugs)
        {
            await _client.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _client.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        _client.Dispose();
    }

    [Fact]
    public async Task Get_ListsEveryWeightClassAndLiftOfTheBoard()
    {
        // Arrange
        (await SaveAsync(new RecordStandardEntry(Class93, "total", 612.5m))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Act
        List<RecordStandard> standards = await GetStandardsAsync(OpenClassicMen);

        // Assert
        string[] lifts = ["squat", "bench", "deadlift", "total", "bench-single", "deadlift-single"];
        List<RecordStandard> expected =
        [
            .. lifts.Select(lift => new RecordStandard("83", Class83, lift, null, null)),
            .. lifts.Select(lift => new RecordStandard("93", Class93, lift, lift == "total" ? 612.5m : null, null)),
        ];
        standards.ShouldBe(expected, ignoreOrder: true);
    }

    [Fact]
    public async Task JuniorsOnlyClass_IsReadAndSavedOnTheJuniorBoard()
    {
        // Act
        HttpResponseMessage response = await SaveAsync(
            new SaveRecordStandardsCommand("m", "junior", null, null, [new RecordStandardEntry("74-m-jr", "squat", 150m)]));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        List<RecordStandard> standards = await GetStandardsAsync("gender=m&ageCategory=junior");
        standards.Single(s => s.WeightCategorySlug == "74-m-jr" && s.Lift == "squat").Weight.ShouldBe(150m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-117.5)]
    public async Task Get_GivesNull_ForStandardOfZeroKgOrLess(double weight)
    {
        // Arrange
        await InsertStandardAsync((decimal)weight, new DateOnly(2022, 1, 1));

        // Act
        RecordStandard standard = await GetSquat83Async();

        // Assert
        standard.Weight.ShouldBeNull();
    }

    [Fact]
    public async Task Get_GivesTheStandardWithTheLatestDate()
    {
        // Arrange
        await InsertStandardAsync(210m, new DateOnly(2023, 1, 1));
        await InsertStandardAsync(230m, new DateOnly(2021, 1, 1));

        // Act
        RecordStandard standard = await GetSquat83Async();

        // Assert
        standard.Weight.ShouldBe(210m);
    }

    [Fact]
    public async Task LastInsertedStandardGoverns_WhenDatesAreEqual()
    {
        // Arrange
        await InsertStandardAsync(200m, new DateOnly(2022, 1, 1));
        await InsertStandardAsync(180m, new DateOnly(2022, 1, 1));
        string name = await AddLifterAsync(await CreateMeetAsync(new DateOnly(2025, 3, 15)), 190m);

        // Act
        RecordStandard standard = await GetSquat83Async();

        // Assert
        standard.Weight.ShouldBe(180m);
        List<RecordEntity> records = (await GetRowsAsync()).Where(r => !r.IsStandard).ToList();
        records.ShouldHaveSingleItem().Weight.ShouldBe(190m, $"{name} lifted more than the standard that governs");
    }

    [Fact]
    public async Task Get_NamesTheLifterTheStandardCredits()
    {
        // Arrange
        (string name, int attemptId) = await AddCreditedLifterAsync();
        await InsertStandardAsync(210m, new DateOnly(2022, 1, 1), attemptId);

        // Act
        RecordStandard standard = await GetSquat83Async();

        // Assert
        standard.ShouldBe(new RecordStandard("83", Class83, "squat", 210m, name));
    }

    [Theory]
    [InlineData("x", "open", "classic", "current-era")]
    [InlineData("m", "kids", "classic", "current-era")]
    [InlineData("m", "open", "raw", "current-era")]
    [InlineData("m", "open", "classic", "no-such-era")]
    public async Task UnknownBoard_IsRefusedAsByTheRecordBoard(string gender, string ageCategory, string equipmentType, string era)
    {
        // Arrange
        string query = $"gender={gender}&ageCategory={ageCategory}&equipmentType={equipmentType}&era={era}";
        HttpResponseMessage board = await _client.GetAsync($"/records?{query}", CancellationToken.None);
        ErrorResponse? expected = await board.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);

        // Act
        HttpResponseMessage read = await _client.GetAsync($"{Path}?{query}", CancellationToken.None);
        HttpResponseMessage save = await SaveAsync(
            new SaveRecordStandardsCommand(gender, ageCategory, equipmentType, era, [new RecordStandardEntry("no-class", "squat", 0m)]));

        // Assert
        board.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        read.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await read.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None)).ShouldBe(expected);
        save.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await save.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None)).ShouldBe(expected);
    }

    [Fact]
    public async Task NoCurrentEra_ReadsAnEmptyListAndRefusesEveryEntry()
    {
        // Arrange
        await using WebApplicationFactory<Program> host = fixture.CreateAuthorizedFactoryWithRecordComputation()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(new DateTimeOffset(2010, 6, 15, 12, 0, 0, TimeSpan.Zero)))));
        using HttpClient client = host.CreateClient();

        // Act
        List<RecordStandard>? standards = await client.GetFromJsonAsync<List<RecordStandard>>($"{Path}?{OpenClassicMen}", CancellationToken.None);
        HttpResponseMessage save = await client.PutAsJsonAsync(
            Path, OpenClassic(new RecordStandardEntry(Class83, "squat", 200m)), CancellationToken.None);

        // Assert
        standards.ShouldBeEmpty();
        await ShouldBeRefusedAsync(save, HttpStatusCode.BadRequest, "Records.InvalidStandardSlot");
    }

    [Fact]
    public async Task Save_AddsAStandardDatedAtTheStartOfTheEra_WhenTheSlotHasNone()
    {
        // Act
        HttpResponseMessage response = await SaveAsync(new RecordStandardEntry(Class83, "squat", 200.5m));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        RecordEntity row = (await GetRowsAsync()).ShouldHaveSingleItem();
        row.EraId.ShouldBe(TestSeedConstants.Era.CurrentId);
        row.AgeCategoryId.ShouldBe(TestSeedConstants.AgeCategory.OpenId);
        row.WeightCategoryId.ShouldBe(TestSeedConstants.WeightCategory.Id83Kg);
        row.RecordCategoryId.ShouldBe(RecordCategory.Squat);
        row.IsRaw.ShouldBeTrue();
        row.Weight.ShouldBe(200.5m);
        row.Date.ShouldBe(CurrentEraStart);
        row.IsStandard.ShouldBeTrue();
        row.IsCurrent.ShouldBeTrue();
        row.AttemptId.ShouldBeNull();
        row.CreatedBy.ShouldBe(TestSeedConstants.User.Username);
    }

    [Fact]
    public async Task Save_ReplacesEveryStandardWithoutALifter_AndKeepsTheNewestDate()
    {
        // Arrange
        await InsertStandardAsync(230m, new DateOnly(2021, 1, 1));
        await InsertStandardAsync(210m, new DateOnly(2023, 5, 1));

        // Act
        HttpResponseMessage response = await SaveAsync(new RecordStandardEntry(Class83, "squat", 205m));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        RecordEntity row = (await GetRowsAsync()).ShouldHaveSingleItem();
        row.Weight.ShouldBe(205m);
        row.Date.ShouldBe(new DateOnly(2023, 5, 1));
    }

    [Fact]
    public async Task Save_LeavesSlotsThatAreNotListed()
    {
        // Arrange
        await SaveAsync(new RecordStandardEntry(Class83, "squat", 200m), new RecordStandardEntry(Class83, "bench", 120m));

        // Act
        await SaveAsync(new RecordStandardEntry(Class83, "squat", 210m), new RecordStandardEntry(Class93, "squat", 220m));

        // Assert
        List<RecordStandard> standards = await GetStandardsAsync(OpenClassicMen);
        standards.Where(s => s.Weight is not null)
            .Select(s => (s.WeightCategorySlug, s.Lift, s.Weight))
            .ShouldBe([(Class83, "squat", 210m), (Class83, "bench", 120m), (Class93, "squat", 220m)], ignoreOrder: true);
        (await GetStandardsAsync("gender=m&ageCategory=open&equipmentType=equipped")).ShouldAllBe(s => s.Weight == null);
    }

    [Fact]
    public async Task Save_RemovesTheStandard_WhenTheWeightIsNull()
    {
        // Arrange
        await InsertStandardAsync(230m, new DateOnly(2021, 1, 1));
        await InsertStandardAsync(210m, new DateOnly(2023, 5, 1));

        // Act
        HttpResponseMessage response = await SaveAsync(
            new RecordStandardEntry(Class83, "squat", null), new RecordStandardEntry(Class83, "bench", null));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetRowsAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(205.0)]
    [InlineData(null)]
    public async Task Save_RefusesTheWholeRequest_WhenAStandardCreditsALifter(double? weight)
    {
        // Arrange
        (_, int attemptId) = await AddCreditedLifterAsync();
        await InsertStandardAsync(190m, new DateOnly(2021, 1, 1));
        await InsertStandardAsync(210m, new DateOnly(2022, 1, 1), attemptId);

        // Act
        HttpResponseMessage response = await SaveAsync(
            new RecordStandardEntry(Class83, "bench", 120m), new RecordStandardEntry(Class83, "squat", (decimal?)weight));

        // Assert
        await ShouldBeRefusedAsync(response, HttpStatusCode.Conflict, "Records.StandardHasLifter");
        (await GetRowsAsync()).Where(r => r.IsStandard).Select(r => r.Weight).ShouldBe([190m, 210m], ignoreOrder: true);
        (await GetRowsAsync(RecordCategory.Bench)).ShouldNotContain(r => r.IsStandard);
    }

    [Theory]
    [InlineData(205.0)]
    [InlineData(null)]
    public async Task Save_LeavesAnOlderStandardWithALifter(double? weight)
    {
        // Arrange
        (_, int attemptId) = await AddCreditedLifterAsync();
        await InsertStandardAsync(190m, new DateOnly(2021, 1, 1), attemptId);
        await InsertStandardAsync(210m, new DateOnly(2022, 1, 1));

        // Act
        HttpResponseMessage response = await SaveAsync(new RecordStandardEntry(Class83, "squat", (decimal?)weight));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        List<decimal> expected = weight is null ? [190m] : [190m, 205m];
        (await GetRowsAsync()).Where(r => r.IsStandard).Select(r => r.Weight).ShouldBe(expected, ignoreOrder: true);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.5)]
    [InlineData(1500.5)]
    [InlineData(200.25)]
    [InlineData(200.49)]
    public async Task Save_RefusesTheWholeRequest_WhenAWeightIsNotAllowed(double weight)
    {
        // Act
        HttpResponseMessage response = await SaveAsync(
            new RecordStandardEntry(Class93, "squat", 200m), new RecordStandardEntry(Class83, "squat", (decimal)weight));

        // Assert
        await ShouldBeRefusedAsync(response, HttpStatusCode.BadRequest, "Records.InvalidStandardWeight");
        (await GetStandardsAsync(OpenClassicMen)).ShouldAllBe(s => s.Weight == null);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1500)]
    public async Task Save_AcceptsTheLimitsOfTheAllowedWeights(double weight)
    {
        // Act
        HttpResponseMessage response = await SaveAsync(new RecordStandardEntry(Class83, "squat", (decimal)weight));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetSquat83Async()).Weight.ShouldBe((decimal)weight);
    }

    [Theory]
    [InlineData("999-m", "squat")]
    [InlineData("63-f", "squat")]
    [InlineData("105-m", "squat")]
    [InlineData("74-m-jr", "squat")]
    [InlineData(Class83, "snatch")]
    [InlineData(Class93, "squat")]
    public async Task Save_RefusesTheWholeRequest_WhenASlotIsNotOnTheBoardOrIsListedTwice(string weightClass, string lift)
    {
        // Act
        HttpResponseMessage response = await SaveAsync(
            new RecordStandardEntry(Class93, "squat", 200m),
            new RecordStandardEntry(Class93, "bench", 0m),
            new RecordStandardEntry(weightClass, lift, 200m));

        // Assert
        await ShouldBeRefusedAsync(response, HttpStatusCode.BadRequest, "Records.InvalidStandardSlot");
        (await GetStandardsAsync(OpenClassicMen)).ShouldAllBe(s => s.Weight == null);
    }

    [Theory]
    [InlineData("""{"gender":"m","ageCategory":"open"}""", "Records.InvalidStandardSlot")]
    [InlineData("""{"gender":"m","ageCategory":"open","entries":[null]}""", "Records.InvalidStandardSlot")]
    [InlineData("""{"gender":"m","ageCategory":"open","entries":[{"weight":100}]}""", "Records.InvalidStandardSlot")]
    [InlineData("""{"ageCategory":"open","entries":[]}""", "Records.InvalidGender")]
    [InlineData("""{"gender":"m","entries":[]}""", "Records.InvalidAgeCategory")]
    public async Task Save_RefusesABodyWithMissingValues(string json, string code)
    {
        // Arrange
        using StringContent body = new(json, System.Text.Encoding.UTF8, "application/json");

        // Act
        HttpResponseMessage response = await _client.PutAsync(Path, body, CancellationToken.None);

        // Assert
        await ShouldBeRefusedAsync(response, HttpStatusCode.BadRequest, code);
    }

    [Fact]
    public async Task Save_ChangesNothing_WhenTheListIsEmpty()
    {
        // Arrange
        await SaveAsync(new RecordStandardEntry(Class83, "squat", 200m));

        // Act
        HttpResponseMessage response = await SaveAsync();

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetRowsAsync()).ShouldHaveSingleItem().Weight.ShouldBe(200m);
    }

    [Fact]
    public async Task EraThatHasNotStarted_IsReadAndSavedByItsSlug()
    {
        // Arrange
        await using TwoEraDatabase database = await TwoEraDatabase.CreateAsync(sqlServer);
        await using WebApplicationFactory<Program> host = database.CreateHostAt(new DateTimeOffset(2027, 6, 15, 12, 0, 0, TimeSpan.Zero))
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.AddAuthentication(TestAuthHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, options => { })));
        using HttpClient client = host.CreateClient();

        // Act
        await client.SaveStandardAsync("m", "open", "classic", "105-m", "squat", 250m, TwoEraDatabase.SecondEraSlug);

        // Assert
        List<RecordStandard>? upcoming = await client.GetFromJsonAsync<List<RecordStandard>>(
            $"{Path}?{OpenClassicMen}&era={TwoEraDatabase.SecondEraSlug}", CancellationToken.None);
        upcoming.ShouldNotBeNull().Single(s => s.Weight is not null)
            .ShouldBe(new RecordStandard("105", "105-m", "squat", 250m, null));
        List<RecordStandard>? current = await client.GetFromJsonAsync<List<RecordStandard>>($"{Path}?{OpenClassicMen}", CancellationToken.None);
        current.ShouldNotBeNull().ShouldAllBe(s => s.Weight == null);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    [InlineData(true, HttpStatusCode.Forbidden)]
    public async Task BothRoutes_RequireTheAdminRole(bool signedIn, HttpStatusCode expected)
    {
        // Arrange
        using HttpClient client = signedIn ? fixture.CreateNonAdminAuthorizedHttpClient() : fixture.Factory!.CreateClient();

        // Act
        HttpResponseMessage read = await client.GetAsync($"{Path}?{OpenClassicMen}", CancellationToken.None);
        HttpResponseMessage save = await client.PutAsJsonAsync(
            Path, OpenClassic(new RecordStandardEntry(Class83, "squat", 200m)), CancellationToken.None);

        // Assert
        read.StatusCode.ShouldBe(expected);
        save.StatusCode.ShouldBe(expected);
        (await GetRowsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Save_ReturnsUnauthorized_WhenTheUserIsUnknown()
    {
        // Arrange
        using HttpClient client = fixture.CreateNoNameClaimHttpClient();

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync(
            Path, OpenClassic(new RecordStandardEntry(Class83, "squat", 200m)), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task StandardAboveTheRecord_TakesTheSlotUntilALiftExceedsIt()
    {
        // Arrange
        await AddLifterAsync(await CreateMeetAsync(new DateOnly(2025, 3, 15)), 190m);
        RecordEntry before = await GetBoardSquatAsync();

        // Act
        await SaveAsync(new RecordStandardEntry(Class83, "squat", 200m));
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        RecordEntry withStandard = await GetBoardSquatAsync();
        await AddLifterAsync(await CreateMeetAsync(new DateOnly(2025, 6, 15)), 200m);
        RecordEntry afterEqualLift = await GetBoardSquatAsync();
        List<RecordEntity> rowsAfterEqualLift = await GetRowsAsync();
        string winner = await AddLifterAsync(await CreateMeetAsync(new DateOnly(2025, 9, 15)), 200.5m);
        RecordEntry afterHeavierLift = await GetBoardSquatAsync();

        // Assert
        before.Weight.ShouldBe(190m);
        withStandard.Weight.ShouldBe(200m);
        withStandard.IsStandard.ShouldBeTrue();
        withStandard.Athlete.ShouldBeNull();
        afterEqualLift.ShouldBe(withStandard);
        rowsAfterEqualLift.ShouldHaveSingleItem().IsStandard.ShouldBeTrue();
        afterHeavierLift.Weight.ShouldBe(200.5m);
        afterHeavierLift.Athlete.ShouldBe(winner);
    }

    [Fact]
    public async Task RemovingTheStandard_BringsTheRecordBack()
    {
        // Arrange
        string holder = await AddLifterAsync(await CreateMeetAsync(new DateOnly(2025, 3, 15)), 190m);
        await SaveAsync(new RecordStandardEntry(Class83, "squat", 200m));
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        (await GetRowsAsync()).ShouldHaveSingleItem().IsStandard.ShouldBeTrue("the standard takes the slot from the record");

        // Act
        await SaveAsync(new RecordStandardEntry(Class83, "squat", null));
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        RecordEntry squat = await GetBoardSquatAsync();
        squat.Weight.ShouldBe(190m);
        squat.Athlete.ShouldBe(holder);
        (await GetRowsAsync()).ShouldHaveSingleItem().IsCurrent.ShouldBeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Board_DoesNotMarkARecentStandardAsNew(bool withLifter)
    {
        // Arrange
        int? attemptId = withLifter ? (await AddCreditedLifterAsync()).AttemptId : null;
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        await InsertStandardAsync(210m, today, attemptId);

        // Act
        RecordEntry squat = await GetBoardSquatAsync();

        // Assert
        squat.Weight.ShouldBe(210m);
        squat.Date.ShouldBe(today);
        squat.IsNew.ShouldBeFalse();
    }

    [Fact]
    public async Task Save_ChecksAndWritesUnderTheRecordWriteLock()
    {
        // Arrange
        (_, int attemptId) = await AddCreditedLifterAsync();
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        await using IDbContextTransaction other = await dbContext.Database.BeginTransactionAsync(CancellationToken.None);
        await RecordWriteLock.AcquireAsync(dbContext, CancellationToken.None);

        // Act
        Task<HttpResponseMessage> saving = SaveAsync(new RecordStandardEntry(Class83, "squat", 200m));
        await RegistrationRace.WaitUntilBlockingAsync(dbContext);
        await InsertStandardAsync(dbContext, 210m, new DateOnly(2022, 1, 1), attemptId);
        await other.CommitAsync(CancellationToken.None);
        HttpResponseMessage response = await saving;

        // Assert
        await ShouldBeRefusedAsync(response, HttpStatusCode.Conflict, "Records.StandardHasLifter");
    }

    [Fact]
    public async Task Save_SendsTheChangedSlotsInOneMessageAfterTheCommit()
    {
        // Arrange
        RecordingReader.Log log = new();
        await using WebApplicationFactory<Program> host = CreateHostWithRecordingReader(log);
        using HttpClient client = host.CreateClient();

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync(
            Path,
            OpenClassic(
                new RecordStandardEntry(Class83, "squat", 200m),
                new RecordStandardEntry(Class93, "total", 600m),
                new RecordStandardEntry(Class93, "bench", null)),
            CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        RecordingReader.Message message = await log.NextAsync();
        message.Slots.ShouldBe(
            [Slot(TestSeedConstants.WeightCategory.Id83Kg, RecordCategory.Squat), Slot(TestSeedConstants.WeightCategory.Id93Kg, RecordCategory.Total)],
            ignoreOrder: true);
        message.CommittedStandards.ShouldBe(2);
        await host.Services.GetRequiredService<RecordComputationChannel>().WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        log.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task Save_SendsTheChangedSlots_WhenTheClientLeavesAfterTheCommit()
    {
        // Arrange
        RecordingReader.Log log = new();
        using CancellationTokenSource request = new();
        await using WebApplicationFactory<Program> host = CreateHostWithRecordingReader(
            log,
            services => services.ConfigureDbContext<ResultsDbContext>(options => options.AddInterceptors(new AbortAfterCommit(request))));
        using HttpClient client = host.CreateClient();

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => client.PutAsJsonAsync(
            Path, OpenClassic(new RecordStandardEntry(Class83, "squat", 200m)), request.Token));

        // Assert
        RecordingReader.Message message = await log.NextAsync();
        message.Slots.ShouldBe([Slot(TestSeedConstants.WeightCategory.Id83Kg, RecordCategory.Squat)]);
    }

    [Fact]
    public async Task Save_LogsTheBoardTheNumberOfSlotsAndTheUser()
    {
        // Arrange
        using StandardLogProvider log = new();
        await using WebApplicationFactory<Program> host = fixture.CreateAuthorizedFactoryWithRecordComputation()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(log)));
        using HttpClient client = host.CreateClient();

        // Act
        await client.PutAsJsonAsync(
            Path,
            OpenClassic(new RecordStandardEntry(Class83, "squat", 200m), new RecordStandardEntry(Class93, "total", 600m)),
            CancellationToken.None);

        // Assert
        IReadOnlyDictionary<string, object?> entry = log.Entries.ShouldHaveSingleItem();
        entry["Gender"].ShouldBe("m");
        entry["AgeCategory"].ShouldBe("open");
        entry["EquipmentType"].ShouldBe("classic");
        entry["Era"].ShouldBe("current-era");
        entry["SlotCount"].ShouldBe(2);
        entry["Username"].ShouldBe(TestSeedConstants.User.Username);
        await host.Services.GetRequiredService<RecordComputationChannel>().WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private static SaveRecordStandardsCommand OpenClassic(params RecordStandardEntry[] entries) =>
        new("m", "open", null, null, entries);

    private static SlotKey Slot(int weightCategoryId, RecordCategory category) =>
        new(TestSeedConstants.Era.CurrentId, TestSeedConstants.AgeCategory.OpenId, weightCategoryId, category, IsRaw: true);

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull().Code.ShouldBe(code);
    }

    // The API cannot store these: a chosen date, several standards in one slot, a lifter, and 0 kg or less.
    private static async Task InsertStandardAsync(ResultsDbContext dbContext, decimal weight, DateOnly date, int? attemptId)
    {
        await dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES ({TestSeedConstants.Era.CurrentId}, {TestSeedConstants.AgeCategory.OpenId}, {TestSeedConstants.WeightCategory.Id83Kg}, 1, {weight}, {date}, 1, {attemptId}, 1, 1, 'standards-test')
            """,
            CancellationToken.None);
    }

    private async Task InsertStandardAsync(decimal weight, DateOnly date, int? attemptId = null)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        await InsertStandardAsync(scope.ServiceProvider.GetRequiredService<ResultsDbContext>(), weight, date, attemptId);
    }

    private Task<HttpResponseMessage> SaveAsync(params RecordStandardEntry[] entries) => SaveAsync(OpenClassic(entries));

    private Task<HttpResponseMessage> SaveAsync(SaveRecordStandardsCommand command) =>
        _client.PutAsJsonAsync(Path, command, CancellationToken.None);

    private async Task<List<RecordStandard>> GetStandardsAsync(string query)
    {
        List<RecordStandard>? standards = await _client.GetFromJsonAsync<List<RecordStandard>>($"{Path}?{query}", CancellationToken.None);
        return standards.ShouldNotBeNull();
    }

    private async Task<RecordStandard> GetSquat83Async() =>
        (await GetStandardsAsync(OpenClassicMen)).Single(s => s.WeightCategorySlug == Class83 && s.Lift == "squat");

    private async Task<RecordEntry> GetBoardSquatAsync()
    {
        List<RecordGroup>? groups = await _client.GetFromJsonAsync<List<RecordGroup>>($"/records?{OpenClassicMen}", CancellationToken.None);
        return groups.ShouldNotBeNull().Single(g => g.Lift == "squat").Records.Single(r => r.WeightCategorySlug == Class83);
    }

    private async Task<List<RecordEntity>> GetRowsAsync(RecordCategory category = RecordCategory.Squat)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

        return await dbContext.Set<RecordEntity>()
            .AsNoTracking()
            .Where(r => r.AgeCategoryId == TestSeedConstants.AgeCategory.OpenId)
            .Where(r => r.WeightCategoryId == TestSeedConstants.WeightCategory.Id83Kg)
            .Where(r => r.RecordCategoryId == category)
            .ToListAsync(CancellationToken.None);
    }

    private WebApplicationFactory<Program> CreateHostWithRecordingReader(
        RecordingReader.Log log,
        Action<IServiceCollection>? configure = null) =>
        fixture.CreateAuthorizedFactoryWithRecordComputation().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.Remove(services.Single(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType == typeof(RecordComputationWorker)));
                services.AddSingleton(log);
                services.AddHostedService<RecordingReader>();
                configure?.Invoke(services);
            }));

    private async Task<(string Name, int AttemptId)> AddCreditedLifterAsync()
    {
        string name = await AddLifterAsync(await CreateMeetAsync(new DateOnly(2020, 3, 15)), 150m);
        int participationId = _participations[^1].ParticipationId;

        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        int attemptId = await scope.ServiceProvider.GetRequiredService<ResultsDbContext>().Set<Attempt>()
            .Where(a => a.ParticipationId == participationId)
            .Where(a => a.Discipline == Discipline.Squat)
            .Select(a => a.AttemptId)
            .SingleAsync(CancellationToken.None);

        return (name, attemptId);
    }

    private async Task<int> CreateMeetAsync(DateOnly startDate)
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync(
            "/meets", new CreateMeetCommandBuilder().WithStartDate(startDate).WithIsRaw(true).Build(), CancellationToken.None);
        response.EnsureSuccessStatusCode();
        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _client.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);
        return details!.MeetId;
    }

    // Adds a new lifter in the 83 kg class with a full total, and returns the lifter's name once the records are computed.
    private async Task<string> AddLifterAsync(int meetId, decimal squat)
    {
        string firstName = $"Std{_athleteSlugs.Count}{_suffix}";
        CreateAthleteCommand athlete = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName("Rc")
            .WithGender("m")
            .WithDateOfBirth(new DateOnly(1985, 7, 2))
            .Build();
        (await _client.PostAsJsonAsync("/athletes", athlete, CancellationToken.None)).EnsureSuccessStatusCode();
        string name = $"{firstName} Rc";
        string slug = Slug.Create(name);
        _athleteSlugs.Add(slug);

        HttpResponseMessage response = await _client.PostAsJsonAsync(
            $"/meets/{meetId}/participants",
            new AddParticipantCommandBuilder().WithAthleteSlug(slug).WithBodyWeight(80.5m).Build(),
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
        AddParticipantResponse? added = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = added!.ParticipationId;
        _participations.Add((meetId, participationId));

        foreach ((Discipline discipline, decimal weight) in new[] { (Discipline.Squat, squat), (Discipline.Bench, 100m), (Discipline.Deadlift, 200m) })
        {
            (await _client.PutAsJsonAsync(
                $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
                new RecordAttemptCommandBuilder().WithWeight(weight).Build(),
                CancellationToken.None)).EnsureSuccessStatusCode();
        }

        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        return name;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // Stands in for RecordComputationWorker and keeps each message with the standards committed when it was read.
    private sealed class RecordingReader(RecordComputationChannel channel, IServiceScopeFactory scopeFactory, RecordingReader.Log log) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await foreach (IReadOnlyCollection<SlotKey> slots in channel.ReadAllAsync(stoppingToken))
            {
                await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();

                // READPAST leaves out rows an open transaction still holds.
                int committed = await scope.ServiceProvider.GetRequiredService<ResultsDbContext>().Database
                    .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM Records WITH (READPAST) WHERE IsStandard = 1")
                    .SingleAsync(stoppingToken);
                log.Add(new Message(slots, committed));
                channel.SignalItemCompleted();
            }
        }

        internal sealed record class Message(IReadOnlyCollection<SlotKey> Slots, int CommittedStandards);

        internal sealed class Log
        {
            private readonly Channel<Message> _messages = Channel.CreateUnbounded<Message>();

            internal bool HasMore => _messages.Reader.TryPeek(out _);

            internal void Add(Message message) => _messages.Writer.TryWrite(message);

            internal async Task<Message> NextAsync()
            {
                using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
                return await _messages.Reader.ReadAsync(timeout.Token);
            }
        }
    }

    // Cancels the client's request once the transaction has committed, and waits until the server has noticed.
    private sealed class AbortAfterCommit(CancellationTokenSource request) : DbTransactionInterceptor
    {
        public override async Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            // The host's startup also commits transactions, outside any request.
            if (new HttpContextAccessor().HttpContext is not HttpContext httpContext)
            {
                return;
            }

            CancellationToken aborted = httpContext.RequestAborted;
            await request.CancelAsync();

            TaskCompletionSource noticed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            await using CancellationTokenRegistration registration = aborted.Register(noticed.SetResult);
            await noticed.Task.WaitAsync(TimeSpan.FromSeconds(30), CancellationToken.None);
        }
    }

    // Keeps the values of each Information entry the handlers of standards log.
    private sealed class StandardLogProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<IReadOnlyDictionary<string, object?>> _entries = new();

        public IReadOnlyCollection<IReadOnlyDictionary<string, object?>> Entries => _entries;

        public ILogger CreateLogger(string categoryName) =>
            categoryName.Contains(".Features.Records.Standards.", StringComparison.Ordinal)
                ? new Logger(_entries)
                : NullLogger.Instance;

        public void Dispose()
        {
        }

        private sealed class Logger(ConcurrentQueue<IReadOnlyDictionary<string, object?>> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (logLevel == LogLevel.Information && state is IEnumerable<KeyValuePair<string, object?>> values)
                {
                    entries.Enqueue(values.ToDictionary(v => v.Key, v => v.Value));
                }
            }
        }
    }
}
