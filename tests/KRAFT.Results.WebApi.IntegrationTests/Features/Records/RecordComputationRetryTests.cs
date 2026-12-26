using System.Data.Common;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Meets.GetMeetStream;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using Shouldly;

using RecordEntity = KRAFT.Results.WebApi.Features.Records.Record;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Records;

[Collection(nameof(ComputeRecordsTestsCollection))]
public sealed class RecordComputationRetryTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const decimal SquatWeight = 400.0m;

    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private readonly ManualTimeProvider _clock = new();
    private readonly FailingRecordLockInterceptor _interceptor = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;
    private RecordComputationChannel _channel = null!;
    private int _meetId;

    public async ValueTask InitializeAsync()
    {
        _factory = fixture.CreateAuthorizedFactoryWithRecordComputation().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<TimeProvider>(_clock);
                services.ConfigureDbContext<ResultsDbContext>(options => options.AddInterceptors(_interceptor));
            }));
        _client = _factory.CreateClient();
        _channel = _factory.Services.GetRequiredService<RecordComputationChannel>();
        _meetId = await CreateMeetAndGetIdAsync();
    }

    public async ValueTask DisposeAsync()
    {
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
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task RetriesAfterOneSecond_WhenTheFirstRebuildFails()
    {
        // Arrange
        int participationId = await AddParticipantWithBenchAndDeadliftAsync("RtyA");
        _interceptor.FailNext(1);
        await RecordSquatAsync(participationId);
        await WaitForRetryTimerAsync();

        // Act
        _clock.Advance(TimeSpan.FromSeconds(1));
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        (await CountSquatRecordsAsync(participationId)).ShouldBeGreaterThan(0);
        _interceptor.Failures.ShouldBe(1);
    }

    [Fact]
    public async Task GivesUpAfterFourTries_WhenEveryRebuildFails()
    {
        // Arrange
        int participationId = await AddParticipantWithBenchAndDeadliftAsync("RtyB");

        // Act
        await RecordSquatFailingEveryTryAsync(participationId);

        // Assert
        _interceptor.Failures.ShouldBe(4);
        (await CountSquatRecordsAsync(participationId)).ShouldBe(0);
    }

    [Fact]
    public async Task ProcessesTheNextItem_AfterGivingUp()
    {
        // Arrange
        int failedParticipationId = await AddParticipantWithBenchAndDeadliftAsync("RtyC");
        int laterParticipationId = await AddParticipantWithBenchAndDeadliftAsync("RtyD");
        await RecordSquatFailingEveryTryAsync(failedParticipationId);

        // Act
        await RecordAttemptAsync(laterParticipationId, Discipline.Squat, SquatWeight + 10.0m);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        (await CountSquatRecordsAsync(laterParticipationId)).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task RaisesTheSignalOfEveryOpenMeetStream_WhenARebuildSucceeds()
    {
        // Arrange
        int participationId = await AddParticipantWithBenchAndDeadliftAsync("RtyE");
        MeetChangeSignal signal = _factory.Services.GetRequiredService<MeetChangeSignal>();
        using MeetChangeSubscription otherMeet = signal.Subscribe(int.MaxValue);
        await RecordSquatAsync(participationId);

        // Act
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        otherMeet.Reader.TryRead(out bool _).ShouldBeTrue();
    }

    [Fact]
    public async Task RaisesNoMeetSignal_WhenEveryRebuildFails()
    {
        // Arrange
        int participationId = await AddParticipantWithBenchAndDeadliftAsync("RtyF");
        MeetChangeSignal signal = _factory.Services.GetRequiredService<MeetChangeSignal>();
        using MeetChangeSubscription otherMeet = signal.Subscribe(int.MaxValue);

        // Act
        await RecordSquatFailingEveryTryAsync(participationId);

        // Assert
        otherMeet.Reader.TryRead(out bool _).ShouldBeFalse();
    }

    [Fact]
    public async Task StopsPromptlyAndCompletesTheItem_WhenShutDownDuringAWait()
    {
        // Arrange
        RecordComputationChannel channel = new();
        ManualTimeProvider clock = new();
        using RecordComputationWorker worker = new(
            channel,
            new MeetChangeSignal(),
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            clock,
            NullLogger<RecordComputationWorker>.Instance);
        _interceptor.FailNext(1);
        await worker.StartAsync(TestContext.Current.CancellationToken);
        await channel.WriteAsync(
            [new SlotKey(TestSeedConstants.Era.CurrentId, TestSeedConstants.AgeCategory.OpenId, TestSeedConstants.WeightCategory.Id83Kg, RecordCategory.Squat, IsRaw: true)],
            TestContext.Current.CancellationToken);
        await WaitForRetryTimerAsync(clock);
        using CancellationTokenSource stopTimeout = new(TimeSpan.FromSeconds(10));

        // Act
        await worker.StopAsync(stopTimeout.Token);

        // Assert
        worker.ExecuteTask!.IsCanceled.ShouldBeTrue();
        await channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task RecordSquatFailingEveryTryAsync(int participationId)
    {
        _interceptor.FailNext(4);
        await RecordSquatAsync(participationId);

        foreach (int seconds in new[] { 1, 5, 25 })
        {
            await WaitForRetryTimerAsync();
            _clock.Advance(TimeSpan.FromSeconds(seconds));
        }

        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task WaitForRetryTimerAsync(ManualTimeProvider? clock = null)
    {
        ManualTimeProvider timeProvider = clock ?? _clock;
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));

        while (timeProvider.ActiveTimerCount == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    private async Task<int> CountSquatRecordsAsync(int participationId)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

        int squatAttemptId = await dbContext.Set<Attempt>()
            .Where(a => a.ParticipationId == participationId)
            .Where(a => a.Discipline == Discipline.Squat)
            .Select(a => a.AttemptId)
            .SingleAsync(CancellationToken.None);

        return await dbContext.Set<RecordEntity>()
            .CountAsync(r => r.AttemptId == squatAttemptId, CancellationToken.None);
    }

    private async Task<int> AddParticipantWithBenchAndDeadliftAsync(string prefix)
    {
        string athleteSlug = await CreateAthleteAsync(prefix);
        int participationId = await AddParticipantAsync(athleteSlug);
        await RecordAttemptAsync(participationId, Discipline.Bench, 130.0m);
        await RecordAttemptAsync(participationId, Discipline.Deadlift, 250.0m);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        return participationId;
    }

    private Task RecordSquatAsync(int participationId) =>
        RecordAttemptAsync(participationId, Discipline.Squat, SquatWeight);

    private async Task<string> CreateAthleteAsync(string prefix)
    {
        string firstName = $"{prefix}{_suffix}";
        const string lastName = "Rt";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithGender("m")
            .WithDateOfBirth(new DateOnly(1950, 1, 1))
            .Build();

        HttpResponseMessage response = await _client.PostAsJsonAsync("/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> CreateMeetAndGetIdAsync()
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithIsRaw(true)
            .WithRecordsPossible(true)
            .Build();

        HttpResponseMessage response = await _client.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? meetDetails = await _client.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);
        return meetDetails!.MeetId;
    }

    private async Task<int> AddParticipantAsync(string athleteSlug)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(80.5m)
            .Build();

        HttpResponseMessage response = await _client.PostAsJsonAsync(
            $"/meets/{_meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);

        int participationId = result!.ParticipationId;
        _participations.Add((_meetId, participationId));
        return participationId;
    }

    private async Task RecordAttemptAsync(int participationId, Discipline discipline, decimal weight)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .Build();

        HttpResponseMessage response = await _client.PutAsJsonAsync(
            $"/meets/{_meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    // Only the record rebuild, and deletes that never run while failures are pending, take the record write lock.
    private sealed class FailingRecordLockInterceptor : DbCommandInterceptor
    {
        private int _remaining;
        private int _failures;

        public int Failures => Volatile.Read(ref _failures);

        public void FailNext(int count) => Volatile.Write(ref _remaining, count);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("KRAFT.Records.Write", StringComparison.Ordinal)
                && Interlocked.Decrement(ref _remaining) >= 0)
            {
                Interlocked.Increment(ref _failures);
                throw new InvalidOperationException("Simulated record rebuild failure");
            }

            return ValueTask.FromResult(result);
        }
    }
}
