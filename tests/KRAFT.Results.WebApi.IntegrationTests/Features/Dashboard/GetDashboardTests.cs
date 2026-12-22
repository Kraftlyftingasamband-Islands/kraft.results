using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Dashboard;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Dashboard;

[Collection(nameof(InfraCollection))]
public sealed class GetDashboardTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/dashboard";
    private const string MeetsPath = "/meets";

    private readonly HttpClient _client = fixture.Factory!.CreateClient();
    private readonly HttpClient _authorizedClient = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private string _upcomingMeetSlug = string.Empty;
    private HttpClient _recordClient = null!;
    private RecordComputationChannel _channel = null!;

    async ValueTask IAsyncLifetime.InitializeAsync()
    {
        (_recordClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();

        CreateMeetCommand upcomingCommand = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2099, 6, 1))
            .WithMeetTypeId(1)
            .WithIsRaw(true)
            .WithPublishedResults(false)
            .WithPublishedInCalendar(true)
            .Build();

        HttpResponseMessage upcomingResponse = await _authorizedClient.PostAsJsonAsync(MeetsPath, upcomingCommand, CancellationToken.None);
        upcomingResponse.EnsureSuccessStatusCode();
        _upcomingMeetSlug = upcomingResponse.Headers.Location!.ToString().TrimStart('/');
    }

    async ValueTask IAsyncDisposable.DisposeAsync()
    {
        foreach ((int meetId, int participationId) in _participations)
        {
            await _recordClient.DeleteAsync(
                $"{MeetsPath}/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        await _channel.WaitUntilDrainedAsync(CancellationToken.None);

        if (!string.IsNullOrEmpty(_upcomingMeetSlug))
        {
            await _authorizedClient.DeleteAsync($"{MeetsPath}/{_upcomingMeetSlug}", CancellationToken.None);
        }

        foreach (string slug in _meetSlugs)
        {
            await _authorizedClient.DeleteAsync($"{MeetsPath}/{slug}", CancellationToken.None);
        }

        _client.Dispose();
        _authorizedClient.Dispose();
        _recordClient.Dispose();
    }

    [Fact]
    public async Task ReturnsOk()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _client.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deserializes()
    {
        // Arrange

        // Act
        DashboardSummary? result = await _client.GetFromJsonAsync<DashboardSummary>(Path, CancellationToken.None);

        // Assert
        result.ShouldNotBeNull();
        result.UpcomingMeets.ShouldNotBeNull();
        result.PreviousMeets.ShouldNotBeNull();
        result.TopRankingsMen.ShouldNotBeNull();
        result.TopRankingsWomen.ShouldNotBeNull();
        result.TeamStandingsMen.ShouldNotBeNull();
        result.TeamStandingsWomen.ShouldNotBeNull();
    }

    [Fact]
    public async Task SeasonStats_AreNonNegative()
    {
        // Arrange

        // Act
        DashboardSummary? result = await _client.GetFromJsonAsync<DashboardSummary>(Path, CancellationToken.None);

        // Assert
        result.ShouldNotBeNull();
        result.SeasonStats.Meets.ShouldBeGreaterThanOrEqualTo(0);
        result.SeasonStats.Athletes.ShouldBeGreaterThanOrEqualTo(0);
        result.SeasonStats.Records.ShouldBeGreaterThanOrEqualTo(0);
        result.SeasonStats.Clubs.ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task UpcomingMeet_ReturnsCategoryIsClassicIsUpcomingAndParticipantCount()
    {
        // Act
        DashboardSummary? result = await _client.GetFromJsonAsync<DashboardSummary>(Path, CancellationToken.None);

        // Assert
        DashboardSummary dashboard = result.ShouldNotBeNull();
        dashboard.UpcomingMeets.ShouldContain(m => m.Slug == _upcomingMeetSlug);
        MeetSummary meet = dashboard.UpcomingMeets.First(m => m.Slug == _upcomingMeetSlug);
        meet.ShouldSatisfyAllConditions(
            () => meet.Category.ShouldBe(KRAFT.Results.Contracts.Constants.Powerlifting),
            () => meet.IsClassic.ShouldBeTrue(),
            () => meet.IsUpcoming.ShouldBeTrue(),
            () => meet.ParticipantCount.ShouldBe(0));
    }

    [Fact]
    public async Task WhenCurrentYearHasEligibleMeet_SeasonYearIsCurrentYear()
    {
        // Arrange
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        string meetSlug = await CreateMeetSlugAsync(today);
        await RecordOneAttemptAsync(await GetMeetIdAsync(meetSlug));

        // Act
        DashboardSummary? result = await _client.GetFromJsonAsync<DashboardSummary>(Path, CancellationToken.None);

        // Assert
        result.ShouldNotBeNull().SeasonYear.ShouldBe(today.Year);
    }

    [Fact]
    public async Task TopRankingEntryCarriesResultAndMeet()
    {
        // Arrange
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        string meetSlug = await CreateMeetSlugAsync(today);
        int meetId = await GetMeetIdAsync(meetSlug);
        int participationId = await AddParticipantAsync(meetId);
        _participations.Add((meetId, participationId));
        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, 100.0m);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, 60.0m);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, 120.0m);

        // Act
        DashboardSummary? result = await _client.GetFromJsonAsync<DashboardSummary>(Path, CancellationToken.None);

        // Assert
        RankingEntry entry = result.ShouldNotBeNull().TopRankingsMen
            .Concat(result.TopRankingsWomen)
            .Single(e => e.MeetSlug == meetSlug);
        entry.Result.ShouldBe(280.0m);
        entry.MeetDate.ShouldBe(today);
        entry.MeetTitle.ShouldNotBeNullOrWhiteSpace();
        entry.BodyWeight.ShouldNotBeNull();
        entry.IsClassic.ShouldBeTrue();
    }

    private async Task<string> CreateMeetSlugAsync(DateOnly startDate)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithMeetTypeId(1)
            .WithIsRaw(true)
            .WithPublishedResults(true)
            .WithPublishedInCalendar(false)
            .Build();

        HttpResponseMessage response = await _authorizedClient.PostAsJsonAsync(MeetsPath, command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);
        return slug;
    }

    private async Task<int> GetMeetIdAsync(string meetSlug)
    {
        MeetDetails? meetDetails = await _authorizedClient.GetFromJsonAsync<MeetDetails>(
            $"{MeetsPath}/{meetSlug}", CancellationToken.None);
        return meetDetails!.MeetId;
    }

    private async Task<int> AddParticipantAsync(int meetId)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder().Build();
        HttpResponseMessage response = await _authorizedClient.PostAsJsonAsync(
            $"{MeetsPath}/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        return result!.ParticipationId;
    }

    private async Task RecordOneAttemptAsync(int meetId)
    {
        int participationId = await AddParticipantAsync(meetId);
        _participations.Add((meetId, participationId));

        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(100.0m)
            .Build();

        HttpResponseMessage response = await _recordClient.PutAsJsonAsync(
            $"{MeetsPath}/{meetId}/participants/{participationId}/attempts/{(int)Discipline.Squat}/1",
            command,
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task RecordAttemptAsync(int meetId, int participationId, Discipline discipline, decimal weight)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .Build();

        HttpResponseMessage response = await _recordClient.PutAsJsonAsync(
            $"{MeetsPath}/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }
}
