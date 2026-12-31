using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Dashboard;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Dashboard;

[Collection(nameof(UnpublishedMeetReadsTestsCollection))]
public sealed class GetDashboardUnpublishedTopRankingsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int PowerliftingMeetTypeId = 1;

    // The first day of the year is never in the future, so both meets fall in the dashboard's season year.
    private static readonly DateOnly MeetDate = new(DateTime.UtcNow.Year, 1, 1);

    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<string> _athleteSlugs = [];

    private HttpClient _adminHttpClient = null!;
    private HttpClient _anonymousHttpClient = null!;
    private RecordComputationChannel _channel = null!;
    private string _manSlug = string.Empty;
    private string _womanSlug = string.Empty;
    private string _publishedMeetSlug = string.Empty;
    private string _unpublishedMeetSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_adminHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();
        _anonymousHttpClient = fixture.Factory!.CreateClient();

        _manSlug = await CreateAthleteAsync("Man", "m");
        _womanSlug = await CreateAthleteAsync("Woman", "f");

        (int publishedMeetId, _publishedMeetSlug) = await CreateMeetAsync("Published", publishedResults: true);
        await AddLifterAsync(publishedMeetId, _manSlug, bodyWeight: 82.0m, squat: 300.0m, bench: 200.0m, deadlift: 320.0m);
        await AddLifterAsync(publishedMeetId, _womanSlug, bodyWeight: 62.0m, squat: 250.0m, bench: 150.0m, deadlift: 270.0m);

        (int unpublishedMeetId, _unpublishedMeetSlug) = await CreateMeetAsync("Unpublished", publishedResults: false);
        await AddLifterAsync(unpublishedMeetId, _manSlug, bodyWeight: 82.0m, squat: 350.0m, bench: 250.0m, deadlift: 370.0m);
        await AddLifterAsync(unpublishedMeetId, _womanSlug, bodyWeight: 62.0m, squat: 300.0m, bench: 200.0m, deadlift: 320.0m);
    }

    public async ValueTask DisposeAsync()
    {
        foreach ((int meetId, int participationId) in _participations)
        {
            await _adminHttpClient.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        await _channel.WaitUntilDrainedAsync(CancellationToken.None);

        foreach (string slug in _meetSlugs)
        {
            await _adminHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _adminHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        _adminHttpClient.Dispose();
        _anonymousHttpClient.Dispose();
    }

    [Theory]
    [InlineData("m", 820)]
    [InlineData("f", 670)]
    public async Task TopRankings_ShowThePublishedResult_WhenAnUnpublishedMeetHasAHeavierOne(string gender, int publishedTotal)
    {
        // Arrange
        string athleteSlug = gender == "m" ? _manSlug : _womanSlug;

        // Act
        DashboardSummary? summary = await _anonymousHttpClient.GetFromJsonAsync<DashboardSummary>("/dashboard", CancellationToken.None);

        // Assert
        summary.ShouldNotBeNull();
        IReadOnlyList<RankingEntry> rankings = gender == "m" ? summary.TopRankingsMen : summary.TopRankingsWomen;
        rankings.ShouldNotContain(e => e.MeetSlug == _unpublishedMeetSlug);
        RankingEntry entry = rankings.Single(e => e.AthleteSlug == athleteSlug);
        entry.MeetSlug.ShouldBe(_publishedMeetSlug);
        entry.Result.ShouldBe(publishedTotal);
    }

    private async Task<(int MeetId, string MeetSlug)> CreateMeetAsync(string title, bool publishedResults)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithTitle($"{title} top {_suffix}")
            .WithStartDate(MeetDate)
            .WithMeetTypeId(PowerliftingMeetTypeId)
            .WithIsRaw(true)
            .WithPublishedResults(publishedResults)
            .Build();

        HttpResponseMessage response = await _adminHttpClient.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _adminHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);
        return (details!.MeetId, slug);
    }

    private async Task<string> CreateAthleteAsync(string lastName, string gender)
    {
        string firstName = $"Unpubtop{_suffix}";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithGender(gender)
            .WithDateOfBirth(new DateOnly(1990, 1, 1))
            .WithCountryCode("ISL")
            .Build();

        HttpResponseMessage response = await _adminHttpClient.PostAsJsonAsync("/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task AddLifterAsync(int meetId, string athleteSlug, decimal bodyWeight, decimal squat, decimal bench, decimal deadlift)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(bodyWeight)
            .WithAgeCategorySlug("open")
            .Build();

        HttpResponseMessage response = await _adminHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? added = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = added!.ParticipationId;
        _participations.Add((meetId, participationId));

        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, squat);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, bench);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, deadlift);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task RecordAttemptAsync(int meetId, int participationId, Discipline discipline, decimal weight)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .WithGood(true)
            .Build();

        HttpResponseMessage response = await _adminHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}
