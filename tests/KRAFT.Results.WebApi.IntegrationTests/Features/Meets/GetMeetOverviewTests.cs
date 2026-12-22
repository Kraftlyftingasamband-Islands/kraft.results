using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

// Both lists span the whole database, so these tests run in their own collection (own database)
// where no other test class seeds meets.
[Collection(nameof(GetMeetOverviewTestsCollection))]
public sealed class GetMeetOverviewTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/meets/overview";
    private const string MeetsPath = "/meets";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private readonly HttpClient _client = fixture.Factory!.CreateClient();
    private readonly HttpClient _authorizedClient = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _recordClient = null!;
    private RecordComputationChannel _channel = null!;

    ValueTask IAsyncLifetime.InitializeAsync()
    {
        (_recordClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();
        return ValueTask.CompletedTask;
    }

    async ValueTask IAsyncDisposable.DisposeAsync()
    {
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

        _client.Dispose();
        _authorizedClient.Dispose();
        _recordClient.Dispose();
    }

    [Fact]
    public async Task ReturnsOk_ForAnonymousVisitor()
    {
        // Act
        HttpResponseMessage response = await _client.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Upcoming_ListsMeetStartingAfterToday_AsNotOngoing()
    {
        // Arrange
        Meet upcoming = await CreateMeetAsync(Today.AddDays(10));

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        MeetSummary meet = overview.Upcoming.ShouldHaveSingleItem();
        meet.Slug.ShouldBe(upcoming.Slug);
        meet.ShouldSatisfyAllConditions(
            () => meet.IsUpcoming.ShouldBeTrue(),
            () => meet.IsOngoing.ShouldBeFalse());
    }

    [Fact]
    public async Task Upcoming_LeavesOutMeetNotPublishedInCalendar()
    {
        // Arrange
        await CreateMeetAsync(Today.AddDays(10), publishedInCalendar: false);

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        overview.Upcoming.ShouldBeEmpty();
    }

    [Fact]
    public async Task SingleDayMeetToday_IsOngoing()
    {
        // Arrange
        Meet today = await CreateMeetAsync(Today);

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        MeetSummary meet = overview.Upcoming.ShouldHaveSingleItem();
        meet.Slug.ShouldBe(today.Slug);
        meet.ShouldSatisfyAllConditions(
            () => meet.IsOngoing.ShouldBeTrue(),
            () => meet.IsUpcoming.ShouldBeFalse());
    }

    [Fact]
    public async Task MeetEndingToday_IsOngoing()
    {
        // Arrange
        Meet multiDay = await CreateMeetAsync(Today.AddDays(-2), endDate: Today);

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        MeetSummary meet = overview.Upcoming.ShouldHaveSingleItem();
        meet.Slug.ShouldBe(multiDay.Slug);
        meet.IsOngoing.ShouldBeTrue();
    }

    [Fact]
    public async Task MeetEndedYesterday_LeavesUpcoming()
    {
        // Arrange
        await CreateMeetAsync(Today.AddDays(-3), endDate: Today.AddDays(-1));

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        overview.Upcoming.ShouldBeEmpty();
    }

    [Fact]
    public async Task Upcoming_ListsOngoingFirst_ThenByStartDateAndMeetId()
    {
        // Arrange
        Meet later = await CreateMeetAsync(Today.AddDays(20));
        Meet soonFirst = await CreateMeetAsync(Today.AddDays(5));
        Meet soonSecond = await CreateMeetAsync(Today.AddDays(5));
        Meet ongoing = await CreateMeetAsync(Today.AddDays(-1), endDate: Today.AddDays(1));

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        overview.Upcoming.Select(m => m.Slug)
            .ShouldBe([ongoing.Slug, soonFirst.Slug, soonSecond.Slug, later.Slug]);
    }

    [Fact]
    public async Task LatestResults_ListsPublishedMeetWithAttempts_ThatEndedBeforeToday()
    {
        // Arrange
        Meet finished = await CreateMeetAsync(Today.AddDays(-1));
        await RecordSquatAsync(finished);

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        overview.LatestResults.ShouldHaveSingleItem().Slug.ShouldBe(finished.Slug);
    }

    [Fact]
    public async Task LatestResults_LeavesOutOngoingMeet_EvenWithAttempts()
    {
        // Arrange
        Meet ongoing = await CreateMeetAsync(Today.AddDays(-1), endDate: Today);
        await RecordSquatAsync(ongoing);

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        overview.LatestResults.ShouldBeEmpty();
    }

    [Fact]
    public async Task LatestResults_LeavesOutMeetWithoutAttempts()
    {
        // Arrange
        Meet meet = await CreateMeetAsync(Today.AddDays(-1));
        await AddParticipantAsync(meet);

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        overview.LatestResults.ShouldBeEmpty();
    }

    [Fact]
    public async Task LatestResults_LeavesOutUnpublishedMeet()
    {
        // Arrange
        Meet meet = await CreateMeetAsync(Today.AddDays(-1), publishedResults: false);
        await RecordSquatAsync(meet);

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        overview.LatestResults.ShouldBeEmpty();
    }

    [Fact]
    public async Task LatestResults_IncludesMeetNotPublishedInCalendar()
    {
        // Arrange
        Meet meet = await CreateMeetAsync(Today.AddDays(-1), publishedInCalendar: false);
        await RecordSquatAsync(meet);

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        overview.LatestResults.ShouldHaveSingleItem().Slug.ShouldBe(meet.Slug);
    }

    [Fact]
    public async Task LatestResults_AreTheTenNewest_NewestFirst()
    {
        // Arrange
        List<Meet> meets = [];
        for (int daysAgo = 11; daysAgo >= 1; daysAgo--)
        {
            Meet meet = await CreateMeetAsync(Today.AddDays(-daysAgo));
            await RecordSquatAsync(meet);
            meets.Add(meet);
        }

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        overview.LatestResults.Select(m => m.Slug)
            .ShouldBe(meets.Skip(1).Reverse().Select(m => m.Slug));
    }

    [Fact]
    public async Task LatestResults_WhenTwoMeetsShareStartDate_HigherMeetIdComesFirst()
    {
        // Arrange
        Meet first = await CreateMeetAsync(Today.AddDays(-1));
        await RecordSquatAsync(first);
        Meet second = await CreateMeetAsync(Today.AddDays(-1));
        await RecordSquatAsync(second);

        // Act
        MeetOverview overview = await GetOverviewAsync();

        // Assert
        second.MeetId.ShouldBeGreaterThan(first.MeetId);
        overview.LatestResults.Select(m => m.Slug).ShouldBe([second.Slug, first.Slug]);
    }

    [Theory]
    [InlineData("domestic", false)]
    [InlineData("international", true)]
    public async Task Upcoming_WithScope_ListsOnlyMeetsInThatScope(string scope, bool expectedInternational)
    {
        // Arrange
        Meet domestic = await CreateMeetAsync(Today.AddDays(10));
        Meet international = await CreateMeetAsync(Today.AddDays(11), isInternational: true);

        // Act
        MeetOverview overview = await GetOverviewAsync(scope);

        // Assert
        overview.Upcoming.Select(m => m.Slug).ShouldBe([expectedInternational ? international.Slug : domestic.Slug]);
    }

    [Theory]
    [InlineData("domestic", false)]
    [InlineData("international", true)]
    public async Task LatestResults_WithScope_ListsOnlyMeetsInThatScope(string scope, bool expectedInternational)
    {
        // Arrange
        Meet domestic = await CreateMeetAsync(Today.AddDays(-2));
        await RecordSquatAsync(domestic);
        Meet international = await CreateMeetAsync(Today.AddDays(-1), isInternational: true);
        await RecordSquatAsync(international);

        // Act
        MeetOverview overview = await GetOverviewAsync(scope);

        // Assert
        overview.LatestResults.Select(m => m.Slug).ShouldBe([expectedInternational ? international.Slug : domestic.Slug]);
    }

    [Fact]
    public async Task LatestResults_WithScope_AreTheTenNewestInThatScope()
    {
        // Arrange
        List<string> domesticSlugs = [];
        for (int daysAgo = 2; daysAgo <= 12; daysAgo++)
        {
            Meet meet = await CreateMeetAsync(Today.AddDays(-daysAgo));
            await RecordSquatAsync(meet);
            domesticSlugs.Add(meet.Slug);
        }

        Meet international = await CreateMeetAsync(Today.AddDays(-1), isInternational: true);
        await RecordSquatAsync(international);

        // Act
        MeetOverview overview = await GetOverviewAsync("domestic");

        // Assert
        overview.LatestResults.Select(m => m.Slug).ShouldBe(domesticSlugs.Take(10));
    }

    [Fact]
    public async Task UnknownScope_IsIgnored()
    {
        // Arrange
        Meet domestic = await CreateMeetAsync(Today.AddDays(10));
        Meet international = await CreateMeetAsync(Today.AddDays(11), isInternational: true);

        // Act
        MeetOverview overview = await GetOverviewAsync("abroad");

        // Assert
        overview.Upcoming.Select(m => m.Slug).ShouldBe([domestic.Slug, international.Slug]);
    }

    private async Task<MeetOverview> GetOverviewAsync(string? scope = null)
    {
        string path = scope is null ? Path : $"{Path}?scope={Uri.EscapeDataString(scope)}";
        MeetOverview? overview = await _client.GetFromJsonAsync<MeetOverview>(path, CancellationToken.None);
        return overview.ShouldNotBeNull();
    }

    private async Task<Meet> CreateMeetAsync(
        DateOnly startDate,
        DateOnly? endDate = null,
        bool publishedInCalendar = true,
        bool publishedResults = true,
        bool isInternational = false)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithEndDate(endDate)
            .WithMeetTypeId(1)
            .WithIsRaw(true)
            .WithPublishedResults(publishedResults)
            .WithPublishedInCalendar(publishedInCalendar)
            .WithIsInternational(isInternational)
            .WithShowTeamPoints(!isInternational)
            .Build();

        HttpResponseMessage response = await _authorizedClient.PostAsJsonAsync(MeetsPath, command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _authorizedClient.GetFromJsonAsync<MeetDetails>(
            $"{MeetsPath}/{slug}", CancellationToken.None);
        return new Meet(slug, details!.MeetId);
    }

    private async Task<int> AddParticipantAsync(Meet meet)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(Constants.TestAthleteSlug)
            .WithBodyWeight(80.5m)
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

    private async Task RecordSquatAsync(Meet meet)
    {
        int participationId = await AddParticipantAsync(meet);

        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(100m)
            .WithGood(true)
            .Build();

        HttpResponseMessage response = await _recordClient.PutAsJsonAsync(
            $"{MeetsPath}/{meet.MeetId}/participants/{participationId}/attempts/{(int)Discipline.Squat}/1",
            command,
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private sealed record Meet(string Slug, int MeetId);
}
