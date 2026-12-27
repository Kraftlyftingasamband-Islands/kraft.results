using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

// Other tests leave platforms run today behind, so each test runs its meet on a day of its own, years ahead, with the
// API's clock moved to that morning so two hours later is still the same day.
[Collection(nameof(NominationsCollection))]
public sealed class RunningPlatformsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/platforms/running";
    private static int _nextDay = 400;

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _anonymous = fixture.Factory!.CreateClient();
    private readonly ManualTimeProvider _clock = new();
    private readonly int _day = Interlocked.Increment(ref _nextDay);
    private WebApplicationFactory<Program>? _factory;
    private HttpClient _client = null!;

    public ValueTask InitializeAsync()
    {
        _factory = fixture.Factory!.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddAuthentication(TestAuthHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, options => { });
                services.AddSingleton<TimeProvider>(_clock);
            }));
        _client = _factory.CreateClient();
        DateTimeOffset morningOfOurDay = new(NominationTestApi.Today.AddDays(_day), new TimeOnly(10, 0), TimeSpan.Zero);
        _clock.Advance(morningOfOurDay - _clock.GetUtcNow());
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        _admin.Dispose();
        _anonymous.Dispose();

        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
    }

    [Fact]
    public async Task ReturnsTrue_WhileAPlatformWithLiftsLeftHadAnActionWithinTwoHours()
    {
        // Arrange
        string meet = await MeetRunOnOurDayAsync();
        await MarkAsync(meet, times: 1);
        _clock.Advance(TimeSpan.FromHours(2) - TimeSpan.FromMinutes(1));

        // Act
        RunningPlatforms answer = await AskAsync();

        // Assert
        answer.Running.ShouldBeTrue();
    }

    [Fact]
    public async Task ReturnsFalse_WhenEveryLiftOnThePlatformIsMarked()
    {
        // Arrange
        string meet = await MeetRunOnOurDayAsync();
        await MarkAsync(meet, times: 9);

        // Act
        RunningPlatforms answer = await AskAsync();

        // Assert
        answer.Running.ShouldBeFalse();
    }

    [Fact]
    public async Task ReturnsFalse_TwoHoursAfterThePlatformsLastAction()
    {
        // Arrange
        string meet = await MeetRunOnOurDayAsync();
        await MarkAsync(meet, times: 1);
        _clock.Advance(TimeSpan.FromHours(2));

        // Act
        RunningPlatforms answer = await AskAsync();

        // Assert
        answer.Running.ShouldBeFalse();
    }

    [Fact]
    public async Task ReturnsFalse_WhenThePlatformsMeetIsNotOngoingToday()
    {
        // Arrange
        string meet = await MeetRunOnOurDayAsync();
        await MarkAsync(meet, times: 1);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: _day + 1);

        // Act
        RunningPlatforms answer = await AskAsync();

        // Assert
        answer.Running.ShouldBeFalse();
    }

    [Fact]
    public async Task AnswersAnAnonymousCaller()
    {
        // Act
        HttpResponseMessage response = await _anonymous.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(CancellationToken.None)).ShouldBeOneOf("{\"running\":true}", "{\"running\":false}");
    }

    // One lifter with openers in every lift, so nine marks finish the platform.
    private async Task<string> MeetRunOnOurDayAsync()
    {
        (string meet, _) = await LivePlatformTestApi.RunningMeetAsync(_admin, _admin, [[100m, 60m, 120m]], groups: 1);
        await NominationTestApi.MoveMeetAsync(_admin, meet, startsInDays: _day);
        return meet;
    }

    private async Task MarkAsync(string meet, int times)
    {
        for (int i = 0; i < times; i++)
        {
            PlatformState state = (await _client.GetFromJsonAsync<PlatformState>($"/meets/{meet}/platforms/1/", CancellationToken.None))!;
            MarkLiftCommand mark = new(state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round, Good: true);
            (await _client.PostAsJsonAsync($"/meets/{meet}/platforms/1/marks", mark, CancellationToken.None)).EnsureSuccessStatusCode();
        }
    }

    private async Task<RunningPlatforms> AskAsync() =>
        (await _client.GetFromJsonAsync<RunningPlatforms>(Path, CancellationToken.None))!;
}
