using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(UnpublishedMeetReadsTestsCollection))]
public sealed class UnpublishedMeetReadsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int Year = 2019;

    private static readonly DateOnly PublishedMeetDate = new(Year, 5, 4);
    private static readonly DateOnly UnpublishedMeetDate = new(Year, 9, 14);

    private readonly string _suffix = UniqueShortCode.Next();
    private readonly string _clubShortCode = UniqueShortCode.Next();
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private readonly List<string> _meetSlugs = [];

    private HttpClient _adminHttpClient = null!;
    private HttpClient _anonymousHttpClient = null!;
    private RecordComputationChannel _channel = null!;
    private string _clubSlug = string.Empty;
    private string _athleteSlug = string.Empty;
    private string _publishedMeetSlug = string.Empty;
    private string _unpublishedMeetSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_adminHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();
        _anonymousHttpClient = fixture.Factory!.CreateClient();

        int clubId = await CreateClubAsync();
        _athleteSlug = await CreateAthleteAsync();

        int publishedMeetId;
        (publishedMeetId, _publishedMeetSlug) = await CreateMeetAsync("Published", PublishedMeetDate, publishedResults: true);
        await AddLifterAsync(publishedMeetId, clubId, bodyWeight: 82.0m, squat: 150.0m, bench: 100.0m, deadlift: 180.0m);

        int unpublishedMeetId;
        (unpublishedMeetId, _unpublishedMeetSlug) = await CreateMeetAsync("Unpublished", UnpublishedMeetDate, publishedResults: false);
        await AddLifterAsync(unpublishedMeetId, clubId, bodyWeight: 92.0m, squat: 170.0m, bench: 110.0m, deadlift: 200.0m);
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
    public async Task AthleteParticipations_LeaveOutUnpublishedMeet_EvenForAdmins()
    {
        // Act
        List<AthleteParticipation> participations = await GetParticipationsAsync(_adminHttpClient);

        // Assert
        participations.ShouldHaveSingleItem().MeetSlug.ShouldBe(_publishedMeetSlug);
    }

    [Fact]
    public async Task AthletePersonalBests_FallBackToBestPublishedResult()
    {
        // Act
        List<AthletePersonalBest>? personalBests = await _adminHttpClient.GetFromJsonAsync<List<AthletePersonalBest>>(
            $"/athletes/{_athleteSlug}/personalbests", CancellationToken.None);

        // Assert
        personalBests.ShouldNotBeNull();
        AthletePersonalBest squat = personalBests.Single(pb => pb.Discipline == Discipline.Squat);
        squat.Weight.ShouldBe(150.0m);
        squat.MeetSlug.ShouldBe(_publishedMeetSlug);
        personalBests.Single(pb => pb.Discipline == Discipline.None).Weight.ShouldBe(430.0m);
        personalBests.ShouldAllBe(pb => pb.Date == PublishedMeetDate);
    }

    [Fact]
    public async Task AthleteLatestWeightClass_ComesFromMostRecentPublishedMeet()
    {
        // Arrange
        string publishedWeightClass = (await GetParticipationsAsync(_adminHttpClient)).Single().WeightCategory;

        // Act
        AthleteDetails? details = await _adminHttpClient.GetFromJsonAsync<AthleteDetails>(
            $"/athletes/{_athleteSlug}", CancellationToken.None);

        // Assert
        details.ShouldNotBeNull();
        details.LatestWeightCategory.ShouldBe(publishedWeightClass);
    }

    [Fact]
    public async Task Rankings_LeaveOutUnpublishedMeet()
    {
        // Act
        List<RankingEntry> entries = await GetAthleteRankingEntriesAsync();

        // Assert
        entries.ShouldHaveSingleItem().MeetSlug.ShouldBe(_publishedMeetSlug);
    }

    [Fact]
    public async Task TeamCompetition_LeavesOutUnpublishedMeet()
    {
        // Arrange
        int publishedMeetPoints = await GetMeetTeamPointsAsync(_publishedMeetSlug);

        // Act
        int teamCompetitionPoints = await GetTeamCompetitionPointsAsync();

        // Assert
        teamCompetitionPoints.ShouldBe(publishedMeetPoints);
    }

    [Fact]
    public async Task ShowsResultsOnEveryPage_WhenMeetIsPublished()
    {
        // Arrange
        int publishedMeetPoints = await GetMeetTeamPointsAsync(_publishedMeetSlug);

        // Act
        await PublishAsync(_unpublishedMeetSlug, UnpublishedMeetDate, "Unpublished");

        // Assert
        List<AthleteParticipation> participations = await GetParticipationsAsync(_anonymousHttpClient);
        participations.Select(p => p.MeetSlug).ShouldBe([_unpublishedMeetSlug, _publishedMeetSlug], ignoreOrder: true);

        List<AthletePersonalBest>? personalBests = await _anonymousHttpClient.GetFromJsonAsync<List<AthletePersonalBest>>(
            $"/athletes/{_athleteSlug}/personalbests", CancellationToken.None);
        personalBests.ShouldNotBeNull();
        personalBests.Single(pb => pb.Discipline == Discipline.None).Weight.ShouldBe(480.0m);

        AthleteDetails? details = await _anonymousHttpClient.GetFromJsonAsync<AthleteDetails>(
            $"/athletes/{_athleteSlug}", CancellationToken.None);
        details.ShouldNotBeNull();
        details.LatestWeightCategory.ShouldBe(participations.Single(p => p.MeetSlug == _unpublishedMeetSlug).WeightCategory);

        (await GetAthleteRankingEntriesAsync()).ShouldContain(e => e.MeetSlug == _unpublishedMeetSlug);

        int newlyPublishedMeetPoints = await GetMeetTeamPointsAsync(_unpublishedMeetSlug);
        (await GetTeamCompetitionPointsAsync()).ShouldBe(publishedMeetPoints + newlyPublishedMeetPoints);
    }

    private async Task<List<AthleteParticipation>> GetParticipationsAsync(HttpClient client)
    {
        List<AthleteParticipation>? participations = await client.GetFromJsonAsync<List<AthleteParticipation>>(
            $"/athletes/{_athleteSlug}/participations", CancellationToken.None);

        participations.ShouldNotBeNull();
        return participations;
    }

    private async Task<List<RankingEntry>> GetAthleteRankingEntriesAsync()
    {
        RankingsResponse? rankings = await _adminHttpClient.GetFromJsonAsync<RankingsResponse>(
            $"/rankings?discipline=total&year={Year}&gender=m&pageSize=100", CancellationToken.None);

        rankings.ShouldNotBeNull();
        return rankings.Entries.Items.Where(e => e.AthleteSlug == _athleteSlug).ToList();
    }

    private async Task<int> GetMeetTeamPointsAsync(string meetSlug)
    {
        MeetTeamPointsResponse? teamPoints = await _adminHttpClient.GetFromJsonAsync<MeetTeamPointsResponse>(
            $"/meets/{meetSlug}/team-points", CancellationToken.None);

        teamPoints.ShouldNotBeNull();
        int points = teamPoints.Men.Single(s => s.TeamSlug == _clubSlug).TotalPoints;
        points.ShouldBeGreaterThan(0);
        return points;
    }

    private async Task<int> GetTeamCompetitionPointsAsync()
    {
        TeamCompetitionResponse? response = await _adminHttpClient.GetFromJsonAsync<TeamCompetitionResponse>(
            $"/team-competition/{Year}", CancellationToken.None);

        response.ShouldNotBeNull();
        return response.Men.Single(s => s.TeamSlug == _clubSlug).TotalPoints;
    }

    private async Task PublishAsync(string meetSlug, DateOnly startDate, string title)
    {
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle($"{title} {_suffix}")
            .WithStartDate(startDate)
            .WithIsInTeamCompetition(true)
            .WithShowTeamPoints(true)
            .WithPublishedResults(true)
            .Build();

        HttpResponseMessage response = await _adminHttpClient.PutAsJsonAsync(
            $"/meets/{meetSlug}", command, CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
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
        string title = $"Unpubreads{_suffix}";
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
        string firstName = $"Unpubreads{_suffix}";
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
