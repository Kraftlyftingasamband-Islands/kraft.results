using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(MeetsCollection))]
public sealed class UnpublishedMeetResultsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _adminHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _anonymousHttpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly string _clubShortCode = UniqueShortCode.Next();

    private string _meetSlug = string.Empty;
    private int _meetId;
    private int _participationId;
    private string _athleteSlug = string.Empty;
    private string _clubSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        string clubTitle = $"Unpub{_suffix}";
        int clubId = await CreateClubAsync(clubTitle);
        _clubSlug = Slug.Create(clubTitle);

        CreateMeetCommand meetCommand = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2025, 6, 1))
            .WithPublishedResults(false)
            .WithIsInTeamCompetition(true)
            .WithShowTeamPoints(true)
            .Build();

        HttpResponseMessage createResponse = await _adminHttpClient.PostAsJsonAsync(
            "/meets", meetCommand, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();
        _meetSlug = createResponse.Headers.Location!.ToString().TrimStart('/');

        MeetDetails? details = await _adminHttpClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{_meetSlug}", CancellationToken.None);
        int meetId = details!.MeetId;

        _athleteSlug = await CreateAthleteAsync();

        await ClubHistorySeeding.GiveClubAtMeetAsync(fixture, _adminHttpClient, _athleteSlug, clubId, meetId);

        AddParticipantCommand participantCommand = new AddParticipantCommandBuilder()
            .WithAthleteSlug(_athleteSlug)
            .WithBodyWeight(82.0m)
            .Build();

        HttpResponseMessage addResponse = await _adminHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", participantCommand, CancellationToken.None);
        addResponse.EnsureSuccessStatusCode();
        AddParticipantResponse? added = await addResponse.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);

        _meetId = meetId;
        _participationId = added!.ParticipationId;

        await RecordAttemptAsync(meetId, added.ParticipationId, Discipline.Squat, 150.0m);
        await RecordAttemptAsync(meetId, added.ParticipationId, Discipline.Bench, 100.0m);
        await RecordAttemptAsync(meetId, added.ParticipationId, Discipline.Deadlift, 180.0m);
    }

    public async ValueTask DisposeAsync()
    {
        if (_participationId != 0)
        {
            await _adminHttpClient.DeleteAsync($"/meets/{_meetId}/participants/{_participationId}", CancellationToken.None);
        }

        if (_meetSlug.Length > 0)
        {
            await _adminHttpClient.DeleteAsync($"/meets/{_meetSlug}", CancellationToken.None);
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
        _nonAdminHttpClient.Dispose();
        _anonymousHttpClient.Dispose();
    }

    [Fact]
    public async Task Participations_ReturnsOkWithEmptyList_WhenAnonymous()
    {
        // Act
        HttpResponseMessage response = await _anonymousHttpClient.GetAsync(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        List<MeetParticipation>? participations = await response.Content
            .ReadFromJsonAsync<List<MeetParticipation>>(CancellationToken.None);
        participations.ShouldNotBeNull();
        participations.ShouldBeEmpty();
    }

    [Fact]
    public async Task Participations_ReturnsEmptyList_WhenSignedInWithoutAdminRole()
    {
        // Act
        List<MeetParticipation>? participations = await _nonAdminHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        participations.ShouldBeEmpty();
    }

    [Fact]
    public async Task Participations_ReturnsResults_WhenAdmin()
    {
        // Act
        List<MeetParticipation>? participations = await _adminHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation participation = participations.ShouldHaveSingleItem();
        participation.AthleteSlug.ShouldBe(_athleteSlug);
        participation.Total.ShouldBe(430.0m);
    }

    [Fact]
    public async Task TeamPoints_ReturnsOkWithEmptyStandings_WhenAnonymous()
    {
        // Act
        HttpResponseMessage response = await _anonymousHttpClient.GetAsync(
            $"/meets/{_meetSlug}/team-points", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        MeetTeamPointsResponse? teamPoints = await response.Content
            .ReadFromJsonAsync<MeetTeamPointsResponse>(CancellationToken.None);
        teamPoints.ShouldNotBeNull();
        teamPoints.IsGenderSplit.ShouldBeTrue();
        teamPoints.Women.ShouldBeEmpty();
        teamPoints.Men.ShouldBeEmpty();
        teamPoints.Combined.ShouldBeEmpty();
    }

    [Fact]
    public async Task TeamPoints_ReturnsEmptyStandings_WhenSignedInWithoutAdminRole()
    {
        // Act
        MeetTeamPointsResponse? teamPoints = await _nonAdminHttpClient.GetFromJsonAsync<MeetTeamPointsResponse>(
            $"/meets/{_meetSlug}/team-points", CancellationToken.None);

        // Assert
        teamPoints.ShouldNotBeNull();
        teamPoints.Men.ShouldBeEmpty();
    }

    [Fact]
    public async Task TeamPoints_ReturnsStandings_WhenAdmin()
    {
        // Act
        MeetTeamPointsResponse? teamPoints = await _adminHttpClient.GetFromJsonAsync<MeetTeamPointsResponse>(
            $"/meets/{_meetSlug}/team-points", CancellationToken.None);

        // Assert
        teamPoints.ShouldNotBeNull();
        teamPoints.Men.ShouldHaveSingleItem().TeamSlug.ShouldBe(_clubSlug);
    }

    private async Task<int> CreateClubAsync(string title)
    {
        CreateClubCommand command = new CreateClubCommandBuilder()
            .WithTitle(title)
            .WithTitleShort(_clubShortCode)
            .WithTitleFull(title)
            .Build();

        HttpResponseMessage response = await _adminHttpClient.PostAsJsonAsync(
            "/teams", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string location = response.Headers.Location!.ToString().TrimStart('/');
        return int.Parse(location, System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<string> CreateAthleteAsync()
    {
        string firstName = $"Unpub{_suffix}";
        const string LastName = "Lifter";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(LastName)
            .WithGender("m")
            .WithDateOfBirth(new DateOnly(1990, 1, 1))
            .Build();

        HttpResponseMessage response = await _adminHttpClient.PostAsJsonAsync(
            "/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        return Slug.Create($"{firstName} {LastName}");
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

        response.EnsureSuccessStatusCode();
    }
}
