using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Dashboard;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Dashboard;

[Collection(nameof(UnpublishedMeetReadsTestsCollection))]
public sealed class GetDashboardUnpublishedTeamStandingsTests(CollectionFixture fixture) : IAsyncLifetime
{
    // The first day of the year is never in the future, so both meets fall in the dashboard's season year.
    private static readonly DateOnly MeetDate = new(DateTime.UtcNow.Year, 1, 1);

    private readonly string _suffix = UniqueShortCode.Next();
    private readonly string _clubShortCode = UniqueShortCode.Next();
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private readonly List<string> _meetSlugs = [];

    private HttpClient _adminHttpClient = null!;
    private HttpClient _anonymousHttpClient = null!;
    private RecordComputationChannel _channel = null!;
    private string _clubSlug = string.Empty;
    private string _athleteSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_adminHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();
        _anonymousHttpClient = fixture.Factory!.CreateClient();

        int clubId = await CreateClubAsync();
        _athleteSlug = await CreateAthleteAsync();

        (int publishedMeetId, _) = await CreateMeetAsync("Published", MeetDate, publishedResults: true);
        await AddLifterAsync(publishedMeetId, clubId, bodyWeight: 82.0m, squat: 150.0m, bench: 100.0m, deadlift: 180.0m);

        (int unpublishedMeetId, _) = await CreateMeetAsync("Unpublished", MeetDate, publishedResults: false);
        await AddLifterAsync(unpublishedMeetId, clubId, bodyWeight: 82.0m, squat: 150.0m, bench: 100.0m, deadlift: 180.0m);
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

        if (_athleteSlug.Length > 0)
        {
            await _adminHttpClient.DeleteAsync($"/athletes/{_athleteSlug}", CancellationToken.None);
        }

        if (_clubSlug.Length > 0)
        {
            await _adminHttpClient.DeleteAsync($"/teams/{_clubSlug}", CancellationToken.None);
        }

        _adminHttpClient.Dispose();
        _anonymousHttpClient.Dispose();
    }

    [Fact]
    public async Task TeamStandings_LeaveOutUnpublishedMeet()
    {
        // Act
        DashboardSummary? summary = await _anonymousHttpClient.GetFromJsonAsync<DashboardSummary>("/dashboard", CancellationToken.None);

        // Assert
        TeamCompetitionStanding club = summary.ShouldNotBeNull().TeamStandingsMen.Single(s => s.TeamSlug == _clubSlug);
        club.TotalPoints.ShouldBe(12);
    }

    private async Task<(int MeetId, string MeetSlug)> CreateMeetAsync(string title, DateOnly startDate, bool publishedResults)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithTitle($"{title} {_suffix}")
            .WithStartDate(startDate)
            .WithIsInTeamCompetition(true)
            .WithShowTeamPoints(true)
            .WithPublishedResults(publishedResults)
            .Build();

        HttpResponseMessage response = await _adminHttpClient.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _adminHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);
        return (details!.MeetId, slug);
    }

    private async Task<int> CreateClubAsync()
    {
        string title = $"Unpubdash{_suffix}";
        CreateClubCommand command = new CreateClubCommandBuilder()
            .WithTitle(title)
            .WithTitleShort(_clubShortCode)
            .WithTitleFull(title)
            .Build();

        HttpResponseMessage response = await _adminHttpClient.PostAsJsonAsync("/teams", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        _clubSlug = Slug.Create(title);

        string location = response.Headers.Location!.ToString().TrimStart('/');
        return int.Parse(location, System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<string> CreateAthleteAsync()
    {
        string firstName = $"Unpubdash{_suffix}";
        const string LastName = "Lifter";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(LastName)
            .WithGender("m")
            .WithDateOfBirth(new DateOnly(1990, 1, 1))
            .WithCountryCode("ISL")
            .Build();

        HttpResponseMessage response = await _adminHttpClient.PostAsJsonAsync("/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        return Slug.Create($"{firstName} {LastName}");
    }

    private async Task AddLifterAsync(int meetId, int clubId, decimal bodyWeight, decimal squat, decimal bench, decimal deadlift)
    {
        await ClubHistorySeeding.GiveClubAtMeetAsync(fixture, _adminHttpClient, _athleteSlug, clubId, meetId);

        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(_athleteSlug)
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
