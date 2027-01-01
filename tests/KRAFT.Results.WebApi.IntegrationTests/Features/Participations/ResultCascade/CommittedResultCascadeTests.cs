using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Participations.ResultCascade;

[Collection(nameof(CommittedResultCascadeTestsCollection))]
public sealed class CommittedResultCascadeTests(CollectionFixture fixture) : IAsyncLifetime
{
    private static readonly DateOnly MeetDate = new(2025, 3, 15);
    private static readonly DateOnly DateOfBirth = new(1995, 1, 1);

    private readonly List<Lifter> _lifters = [];
    private readonly FailingResultCascadeInterceptor _interceptor = new();
    private readonly CascadeLogProvider _log = new();
    private readonly ClientDisconnect _disconnect = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;
    private RecordComputationChannel _channel = null!;
    private string _meetSlug = string.Empty;
    private int _meetId;

    public async ValueTask InitializeAsync()
    {
        _factory = fixture.CreateAuthorizedFactoryWithRecordComputation().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                _disconnect.Register<AttemptRecordedEvent>(services);
                _disconnect.Register<MeetResultInputsChangedEvent>(services);
                _disconnect.RegisterEndOfRequest(services);
                services.AddSingleton<ILoggerProvider>(_log);
                services.ConfigureDbContext<ResultsDbContext>(options => options.AddInterceptors(_interceptor));
            }));
        _client = _factory.CreateClient();
        _channel = _factory.Services.GetRequiredService<RecordComputationChannel>();
    }

    public async ValueTask DisposeAsync()
    {
        _interceptor.FailNext(0);

        foreach (Lifter lifter in _lifters)
        {
            await fixture.ExecuteSqlAsync($"DELETE FROM Bans WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {lifter.Slug})");
            await _client.DeleteAsync($"/meets/{_meetId}/participants/{lifter.ParticipationId}", CancellationToken.None);
        }

        await _channel.WaitUntilDrainedAsync(CancellationToken.None);
        await _client.DeleteAsync($"/meets/{_meetSlug}", CancellationToken.None);

        foreach (Lifter lifter in _lifters)
        {
            await _client.DeleteAsync($"/athletes/{lifter.Slug}", CancellationToken.None);
        }

        _client.Dispose();
        await _factory.DisposeAsync();
        _disconnect.Dispose();
        _log.Dispose();
    }

    [Fact]
    public async Task RecalculatesPlacesAndRecords_WhenTheClientLeavesAfterAnAttemptIsSaved()
    {
        // Arrange
        (Lifter leader, Lifter challenger) = await SeedLeaderAndChallengerAsync();

        // Act
        await _disconnect.SendAsync(token => SaveWinningDeadliftAsync(challenger, token));
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        (await StandingAsync(challenger)).ShouldBe(new Standing(1, 12));
        (await StandingAsync(leader)).ShouldBe(new Standing(2, 9));
        (await CountRecordsAsync(challenger, Discipline.Deadlift)).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task RecalculatesPlacesAndRecords_WhenTheClientLeavesAfterResultsArePublished()
    {
        // Arrange
        await CreateMeetAsync(published: false);
        Lifter leader = await AddLifterWithTotalAsync(extra: 10m);
        Lifter second = await AddLifterWithTotalAsync(extra: 0m);

        // A ban inserted without its domain event leaves stored places stale, so only a recalculation moves the second up.
        await InsertBanWithoutEventAsync(leader);

        // Act
        await _disconnect.SendAsync(PublishAsync);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        (await GetMeetAsync()).PublishedResults.ShouldBeTrue();
        (await StandingAsync(leader)).ShouldBe(new Standing(0, 0));
        (await StandingAsync(second)).ShouldBe(new Standing(1, 12));
        (await CountRecordsAsync(second, Discipline.Squat)).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task CorrectsPlaces_WhenTheFirstRunFails()
    {
        // Arrange
        (Lifter leader, Lifter challenger) = await SeedLeaderAndChallengerAsync();
        _interceptor.FailNext(1);

        // Act
        HttpResponseMessage response = await SaveWinningDeadliftAsync(challenger, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await StandingAsync(challenger)).ShouldBe(new Standing(1, 12));
        (await StandingAsync(leader)).ShouldBe(new Standing(2, 9));
        _log.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
    }

    [Fact]
    public async Task KeepsTheAttemptAndLogsOneError_WhenBothRunsFail()
    {
        // Arrange
        (Lifter _, Lifter challenger) = await SeedLeaderAndChallengerAsync();
        InvalidOperationException failure = new("Simulated cascade failure");
        _interceptor.FailNext(2, () => failure);

        // Act
        HttpResponseMessage response = await SaveWinningDeadliftAsync(challenger, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CountAttemptsAsync(challenger, Discipline.Deadlift)).ShouldBe(1);
        _log.Entries.Select(e => e.Level).ShouldBe([LogLevel.Warning, LogLevel.Error]);
        _log.Entries.ShouldAllBe(e => e.Exception == failure);
        _log.Entries.Select(e => e.Scope).ShouldAllBe(scope =>
            scope is CascadeScope.ParticipationScope && ((CascadeScope.ParticipationScope)scope).ParticipationId == challenger.ParticipationId);
    }

    [Fact]
    public async Task UsesANewDbContext_ForTheSecondRun()
    {
        // Arrange
        (Lifter _, Lifter challenger) = await SeedLeaderAndChallengerAsync();
        _interceptor.FailNext(2);

        // Act
        await SaveWinningDeadliftAsync(challenger, CancellationToken.None);

        // Assert
        _interceptor.FailedContexts.Count.ShouldBe(2);
        _interceptor.FailedContexts.ShouldBeUnique();
    }

    [Fact]
    public async Task DeletesTheAttempt_WhenBothRunsFail()
    {
        // Arrange
        (Lifter leader, Lifter _) = await SeedLeaderAndChallengerAsync();
        _interceptor.FailNext(2);

        // Act
        HttpResponseMessage response = await _client.DeleteAsync(AttemptPath(leader, Discipline.Deadlift), CancellationToken.None);

        // Assert
        await ShouldSucceedAfterTwoFailuresAsync(response);
        (await CountAttemptsAsync(leader, Discipline.Deadlift)).ShouldBe(0);
    }

    [Fact]
    public async Task RemovesTheParticipant_WhenBothRunsFail()
    {
        // Arrange
        (Lifter leader, Lifter _) = await SeedLeaderAndChallengerAsync();
        _interceptor.FailNext(2);

        // Act
        HttpResponseMessage response = await _client.DeleteAsync(ParticipantPath(leader), CancellationToken.None);

        // Assert
        await ShouldSucceedAfterTwoFailuresAsync(response);
        (await fixture.SqlQueryAsync<int>($"SELECT COUNT(*) AS Value FROM Participations WHERE ParticipationId = {leader.ParticipationId}")).Single().ShouldBe(0);
    }

    [Fact]
    public async Task ChangesTheBodyWeight_WhenBothRunsFail()
    {
        // Arrange
        (Lifter leader, Lifter _) = await SeedLeaderAndChallengerAsync();
        _interceptor.FailNext(2);

        // Act
        HttpResponseMessage response = await _client.PatchAsJsonAsync(
            $"/meets/{_meetId}/participations/{leader.ParticipationId}",
            new UpdateParticipationCommand(81.5m, null),
            CancellationToken.None);

        // Assert
        await ShouldSucceedAfterTwoFailuresAsync(response);
        (await fixture.SqlQueryAsync<decimal>($"SELECT Weight AS Value FROM Participations WHERE ParticipationId = {leader.ParticipationId}")).Single().ShouldBe(81.5m);
    }

    [Fact]
    public async Task ChangesTheAthlete_WhenBothRunsFail()
    {
        // Arrange
        (Lifter leader, Lifter _) = await SeedLeaderAndChallengerAsync();
        DateOnly corrected = DateOfBirth.AddDays(1);
        UpdateAthleteCommand command = new UpdateAthleteCommandBuilder()
            .WithFirstName(leader.FirstName)
            .WithLastName(leader.LastName)
            .WithDateOfBirth(corrected)
            .Build();
        _interceptor.FailNext(2);

        // Act
        HttpResponseMessage response = await _client.PutAsJsonAsync($"/athletes/{leader.Slug}", command, CancellationToken.None);

        // Assert
        await ShouldSucceedAfterTwoFailuresAsync(response);
        (await fixture.SqlQueryAsync<DateOnly>($"SELECT CAST(DateOfBirth AS date) AS Value FROM Athletes WHERE Slug = {leader.Slug}")).Single().ShouldBe(corrected);
    }

    [Fact]
    public async Task PublishesResults_WhenBothRunsFail()
    {
        // Arrange
        await CreateMeetAsync(published: false);
        await AddLifterWithTotalAsync(extra: 0m);
        _interceptor.FailNext(2);

        // Act
        HttpResponseMessage response = await PublishAsync(CancellationToken.None);

        // Assert
        await ShouldSucceedAfterTwoFailuresAsync(response);
        (await GetMeetAsync()).PublishedResults.ShouldBeTrue();
    }

    [Fact]
    public async Task SavesTheBan_WhenBothRunsFail()
    {
        // Arrange
        (Lifter leader, Lifter _) = await SeedLeaderAndChallengerAsync();
        _interceptor.FailNext(2);

        // Act
        await AddBanThroughAthleteAsync(leader);

        // Assert
        _interceptor.FailedContexts.Count.ShouldBe(2);
        (await fixture.SqlQueryAsync<int>($"SELECT COUNT(*) AS Value FROM Bans b JOIN Athletes a ON a.AthleteId = b.AthleteId WHERE a.Slug = {leader.Slug}")).Single().ShouldBe(1);
    }

    private async Task ShouldSucceedAfterTwoFailuresAsync(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync(CancellationToken.None);
        response.IsSuccessStatusCode.ShouldBeTrue($"{response.StatusCode} {body}");
        _interceptor.FailedContexts.Count.ShouldBe(2);
    }

    // The challenger lacks only a deadlift, and wins the group with it.
    private async Task<(Lifter Leader, Lifter Challenger)> SeedLeaderAndChallengerAsync()
    {
        await CreateMeetAsync(published: true);
        Lifter leader = await AddLifterWithTotalAsync(extra: 0m);
        Lifter challenger = await AddLifterAsync();
        await RecordAttemptAsync(challenger, Discipline.Squat, 210m);
        await RecordAttemptAsync(challenger, Discipline.Bench, 140m);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        (await StandingAsync(leader)).ShouldBe(new Standing(1, 12));
        return (leader, challenger);
    }

    private async Task<Lifter> AddLifterWithTotalAsync(decimal extra)
    {
        Lifter lifter = await AddLifterAsync();
        await RecordAttemptAsync(lifter, Discipline.Squat, 200m + extra);
        await RecordAttemptAsync(lifter, Discipline.Bench, 130m + extra);
        await RecordAttemptAsync(lifter, Discipline.Deadlift, 250m + extra);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        return lifter;
    }

    private async Task<Lifter> AddLifterAsync()
    {
        CreateAthleteCommand athlete = new CreateAthleteCommandBuilder()
            .WithDateOfBirth(DateOfBirth)
            .Build();
        (await _client.PostAsJsonAsync("/athletes", athlete, CancellationToken.None)).EnsureSuccessStatusCode();
        string slug = Slug.Create($"{athlete.FirstName} {athlete.LastName}");

        AddParticipantCommand participant = new AddParticipantCommandBuilder()
            .WithAthleteSlug(slug)
            .WithAgeCategorySlug("open")
            .Build();
        HttpResponseMessage response = await _client.PostAsJsonAsync($"/meets/{_meetId}/participants", participant, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        AddParticipantResponse added = (await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None))!;

        Lifter lifter = new(slug, athlete.FirstName, athlete.LastName, added.ParticipationId);
        _lifters.Add(lifter);
        return lifter;
    }

    private async Task CreateMeetAsync(bool published)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(MeetDate)
            .WithIsRaw(true)
            .WithPublishedResults(published)
            .Build();
        HttpResponseMessage response = await _client.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        _meetSlug = response.Headers.Location!.ToString().TrimStart('/');
        _meetId = (await GetMeetAsync()).MeetId;
    }

    private async Task<MeetDetails> GetMeetAsync() =>
        (await _client.GetFromJsonAsync<MeetDetails>($"/meets/{_meetSlug}", CancellationToken.None))!;

    private Task<HttpResponseMessage> PublishAsync(CancellationToken cancellationToken) =>
        _client.PostAsync($"/meets/{_meetSlug}/results/publish", content: null, cancellationToken);

    private Task<HttpResponseMessage> SaveWinningDeadliftAsync(Lifter lifter, CancellationToken cancellationToken) =>
        PutAttemptAsync(lifter, Discipline.Deadlift, 260m, cancellationToken);

    private async Task RecordAttemptAsync(Lifter lifter, Discipline discipline, decimal weight) =>
        (await PutAttemptAsync(lifter, discipline, weight, CancellationToken.None)).EnsureSuccessStatusCode();

    private Task<HttpResponseMessage> PutAttemptAsync(Lifter lifter, Discipline discipline, decimal weight, CancellationToken cancellationToken) =>
        _client.PutAsJsonAsync(
            AttemptPath(lifter, discipline),
            new RecordAttemptCommandBuilder().WithWeight(weight).Build(),
            cancellationToken);

    private string ParticipantPath(Lifter lifter) => $"/meets/{_meetId}/participants/{lifter.ParticipationId}";

    private string AttemptPath(Lifter lifter, Discipline discipline) => $"{ParticipantPath(lifter)}/attempts/{(int)discipline}/1";

    private async Task<Standing> StandingAsync(Lifter lifter) =>
        (await fixture.SqlQueryAsync<Standing>($"SELECT Place, TeamPoints FROM Participations WHERE ParticipationId = {lifter.ParticipationId}")).Single();

    private async Task<int> CountAttemptsAsync(Lifter lifter, Discipline discipline) =>
        (await fixture.SqlQueryAsync<int>(
            $"SELECT COUNT(*) AS Value FROM Attempts WHERE ParticipationId = {lifter.ParticipationId} AND DisciplineId = {(int)discipline}")).Single();

    private async Task<int> CountRecordsAsync(Lifter lifter, Discipline discipline) =>
        (await fixture.SqlQueryAsync<int>(
            $"SELECT COUNT(*) AS Value FROM Records r JOIN Attempts a ON a.AttemptId = r.AttemptId WHERE a.ParticipationId = {lifter.ParticipationId} AND a.DisciplineId = {(int)discipline}")).Single();

    private Task InsertBanWithoutEventAsync(Lifter lifter)
    {
        DateTime day = MeetDate.ToDateTime(TimeOnly.MinValue);
        return fixture.ExecuteSqlAsync(
            $"INSERT INTO Bans (AthleteId, FromDate, ToDate) SELECT AthleteId, {day}, {day} FROM Athletes WHERE Slug = {lifter.Slug}");
    }

    // No endpoint adds a ban, so the aggregate is saved as an endpoint would save it.
    private async Task AddBanThroughAthleteAsync(Lifter lifter)
    {
        await using AsyncServiceScope scope = _factory.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        Athlete athlete = await dbContext.Set<Athlete>().SingleAsync(a => a.Slug == lifter.Slug, CancellationToken.None);
        DateTime day = MeetDate.ToDateTime(TimeOnly.MinValue);
        athlete.AddBan(Ban.Create(athlete.AthleteId, day, day).FromResult());
        await dbContext.SaveChangesAsync(CancellationToken.None);
    }

    private sealed record class Lifter(string Slug, string FirstName, string LastName, int ParticipationId);

    private sealed record class Standing(int Place, int? TeamPoints);
}
