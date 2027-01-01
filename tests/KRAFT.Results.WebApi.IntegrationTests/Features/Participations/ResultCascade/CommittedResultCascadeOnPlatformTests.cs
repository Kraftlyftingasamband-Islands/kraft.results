using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Participations.ResultCascade;

[Collection(nameof(CommittedResultCascadeTestsCollection))]
public sealed class CommittedResultCascadeOnPlatformTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly FailingResultCascadeInterceptor _interceptor = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _operator = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = fixture.Factory!.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<ResultsDbContext>(options => options.AddInterceptors(_interceptor))));
        _operator = _factory.CreateClient();
        await PreparationTestApi.SignInAsOperatorAsync(_operator);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _operator.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task MarksTheLift_WhenBothRunsFailWithAConcurrencyConflict()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await LivePlatformTestApi.RunningMeetAsync(_admin, _operator, [[100m, 60m, 120m]], groups: 1);
        FailNextTwoRuns();

        // Act
        HttpResponseMessage response = await MarkAsync(meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _interceptor.FailedContexts.Count.ShouldBe(2);
        (await CountAttemptsAsync(lifters[0])).ShouldBe(1);
    }

    [Fact]
    public async Task TakesTheMarkBack_WhenBothRunsFailWithAConcurrencyConflict()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await LivePlatformTestApi.RunningMeetAsync(_admin, _operator, [[100m, 60m, 120m]], groups: 1);
        (await MarkAsync(meet)).EnsureSuccessStatusCode();
        FailNextTwoRuns();

        // Act
        HttpResponseMessage response = await LivePlatformTestApi.UndoAsync(_operator, meet);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _interceptor.FailedContexts.Count.ShouldBe(2);
        (await CountAttemptsAsync(lifters[0])).ShouldBe(0);
    }

    private void FailNextTwoRuns() =>
        _interceptor.FailNext(2, () => new DbUpdateConcurrencyException("Simulated conflict in the cascade"));

    private async Task<HttpResponseMessage> MarkAsync(string meet)
    {
        PlatformState state = (await _operator.GetFromJsonAsync<PlatformState>($"/meets/{meet}/platforms/1/", CancellationToken.None))!;
        MarkLiftCommand command = new(state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round, Good: true);
        return await _operator.PostAsJsonAsync($"/meets/{meet}/platforms/1/marks", command, CancellationToken.None);
    }

    private async Task<int> CountAttemptsAsync(LiveLifter lifter) =>
        (await fixture.SqlQueryAsync<int>($"SELECT COUNT(*) AS Value FROM Attempts WHERE ParticipationId = {lifter.ParticipationId}")).Single();
}
