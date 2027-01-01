using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;
using KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Attempts;

// The request under test finds no attempt, and another request stores the same one just before its insert.
[Collection(nameof(SimultaneousAttemptTestsCollection))]
public sealed class SimultaneousAttemptTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const decimal FirstWeight = 100m;
    private const decimal SecondWeight = 102.5m;

    private readonly HttpClient _otherClient = fixture.CreateAuthorizedHttpClient();
    private readonly AttemptInsertInterceptor _interceptor = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;
    private string _meet = string.Empty;
    private string _squatPath = string.Empty;
    private int _participationId;

    public async ValueTask InitializeAsync()
    {
        _factory = fixture.CreateAuthorizedFactoryWithRecordComputation().WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<ResultsDbContext>(options => options.AddInterceptors(_interceptor))));
        _client = _factory.CreateClient();

        (_meet, List<LiveLifter> lifters) = await LivePlatformTestApi.RunningMeetAsync(_otherClient, _otherClient, [[FirstWeight, 60m, 120m]], groups: 1);
        _participationId = lifters[0].ParticipationId;
        int meetId = await NominationTestApi.MeetIdAsync(_otherClient, _meet);
        _squatPath = $"/meets/{meetId}/participants/{_participationId}/attempts/{(int)Discipline.Squat}/1";
    }

    public async ValueTask DisposeAsync()
    {
        _otherClient.Dispose();
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task StoresOneAttemptAndAnswersConflict_WhenTwoSavesArriveTogether()
    {
        // Arrange
        _interceptor.BeforeNextInsert(async _ => (await SaveAsync(_otherClient, FirstWeight)).EnsureSuccessStatusCode());

        // Act
        HttpResponseMessage response = await SaveAsync(_client, SecondWeight);

        // Assert
        await ShouldBeConflictAsync(response, ErrorCodes.MeetsAttemptChanged);
        (await StoredWeightsAsync()).ShouldBe([FirstWeight]);
    }

    [Fact]
    public async Task UpdatesTheStoredAttempt_WhenTheLosingSaveIsSentAgain()
    {
        // Arrange
        _interceptor.BeforeNextInsert(async _ => (await SaveAsync(_otherClient, FirstWeight)).EnsureSuccessStatusCode());
        await SaveAsync(_client, SecondWeight);

        // Act
        HttpResponseMessage response = await SaveAsync(_client, SecondWeight);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await StoredWeightsAsync()).ShouldBe([SecondWeight]);
    }

    [Fact]
    public async Task AnswersPlatformChanged_WhenAMarkLosesToASaveFromResultsEntry()
    {
        // Arrange
        _interceptor.BeforeNextInsert(async _ => (await SaveAsync(_otherClient, SecondWeight)).EnsureSuccessStatusCode());

        // Act
        HttpResponseMessage response = await MarkAsync();

        // Assert
        await ShouldBeConflictAsync(response, ErrorCodes.PlatformsChanged);
        (await StoredWeightsAsync()).ShouldBe([SecondWeight]);
    }

    [Fact]
    public async Task AnswersServerError_WhenASaveBreaksAnotherUniqueConstraint()
    {
        // Arrange
        _interceptor.BeforeNextInsert(BreakAnotherUniqueConstraint);

        // Act
        HttpResponseMessage response = await SaveAsync(_client, FirstWeight);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task AnswersServerError_WhenAMarkBreaksAnotherUniqueConstraint()
    {
        // Arrange
        _interceptor.BeforeNextInsert(BreakAnotherUniqueConstraint);

        // Act
        HttpResponseMessage response = await MarkAsync();

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
    }

    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is a compile-time constant")]
    private static Task BreakAnotherUniqueConstraint(DbCommand command)
    {
        command.CommandText = "DECLARE @Other TABLE (Id int UNIQUE); INSERT INTO @Other VALUES (1), (1);";
        return Task.CompletedTask;
    }

    private static async Task ShouldBeConflictAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe(code);
    }

    private Task<HttpResponseMessage> SaveAsync(HttpClient client, decimal weight) =>
        client.PutAsJsonAsync(_squatPath, new RecordAttemptCommand(weight, Good: true), CancellationToken.None);

    private Task<HttpResponseMessage> MarkAsync() =>
        _client.PostAsJsonAsync($"/meets/{_meet}/platforms/1/marks", new MarkLiftCommand(_participationId, Discipline.Squat, 1, Good: true), CancellationToken.None);

    private async Task<List<decimal>> StoredWeightsAsync() =>
        [.. await fixture.SqlQueryAsync<decimal>($"SELECT Weight AS Value FROM Attempts WHERE ParticipationId = {_participationId} AND DisciplineId = {(int)Discipline.Squat} AND Round = 1")];
}
