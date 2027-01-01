using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

// A meet with ResultModeId 2 ("Opinn flokkur og aldursflokkar"): the stored Place is the open-class place.
// With CalcPlaces on the places are worked out from the totals; with it off they are entered by hand.
[Collection(nameof(MeetsCollection))]
public sealed class GetMeetParticipationsOpenAndAgeClassesTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const int OpenAndAgeClasses = 2;

    // The seeded 105 kg class belongs to the 2011-2018 era, when meets of this mode were held.
    private static readonly DateOnly MeetDate = new(2013, 4, 20);
    private static readonly DateOnly OpenBirthDate = MeetDate.AddYears(-35);
    private static readonly DateOnly JuniorBirthDate = MeetDate.AddYears(-20);

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<int> _participationIds = [];
    private int _meetId;
    private string _meetSlug = string.Empty;
    private int _firstOpenParticipationId;
    private int _secondOpenParticipationId;
    private int _juniorParticipationId;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (int participationId in _participationIds)
        {
            await _authorizedHttpClient.DeleteAsync(
                $"/meets/{_meetId}/participants/{participationId}", CancellationToken.None);
        }

        if (_meetId != 0)
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{_meetSlug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _unauthorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task JuniorThirdInOpenClass_IsFirstAmongJuniors_AndKeepsStoredPlace()
    {
        // Arrange
        await SeedMeetAsync(calcPlaces: true);

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation junior = participations.Single(p => p.ParticipationId == _juniorParticipationId);
        junior.ShouldSatisfyAllConditions(
            () => junior.Rank.ShouldBe(3),
            () => junior.AgeCategoryPlace.ShouldBe(1));
    }

    [Fact]
    public async Task OpenLifters_ArePlacedWithinTheOpenCategoryOnly()
    {
        // Arrange
        await SeedMeetAsync(calcPlaces: true);

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        participations.ShouldSatisfyAllConditions(
            () => participations.Single(p => p.ParticipationId == _firstOpenParticipationId).AgeCategoryPlace.ShouldBe(1),
            () => participations.Single(p => p.ParticipationId == _secondOpenParticipationId).AgeCategoryPlace.ShouldBe(2));
    }

    [Fact]
    public async Task DisqualifiedLifter_GetsNoAgeCategoryPlace()
    {
        // Arrange
        await SeedMeetAsync(calcPlaces: true);
        int disqualifiedParticipationId = await AddLifterAsync("Atli", JuniorBirthDate, "junior", 99.8m);
        await RecordAttemptAsync(disqualifiedParticipationId, Discipline.Squat, 1, 300.0m, false);
        await RecordAttemptAsync(disqualifiedParticipationId, Discipline.Squat, 2, 300.0m, false);
        await RecordAttemptAsync(disqualifiedParticipationId, Discipline.Squat, 3, 300.0m, false);

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        participations.ShouldSatisfyAllConditions(
            () => participations.Single(p => p.ParticipationId == disqualifiedParticipationId).AgeCategoryPlace.ShouldBeNull(),
            () => participations.Single(p => p.ParticipationId == _juniorParticipationId).AgeCategoryPlace.ShouldBe(1));
    }

    [Fact]
    public async Task JuniorWithLowerBodyWeight_RanksFirst_WhenTotalsTie()
    {
        // Arrange
        await SeedMeetAsync(calcPlaces: true);
        int lighterJuniorParticipationId = await AddLifterAsync("Atli", JuniorBirthDate, "junior", 99.8m);
        await RecordFullTotalAsync(lighterJuniorParticipationId, 220.0m, 150.0m, 250.0m);

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        participations.ShouldSatisfyAllConditions(
            () => participations.Single(p => p.ParticipationId == lighterJuniorParticipationId).AgeCategoryPlace.ShouldBe(1),
            () => participations.Single(p => p.ParticipationId == _juniorParticipationId).AgeCategoryPlace.ShouldBe(2));
    }

    [Fact]
    public async Task MeetWithoutAutomaticPlaces_ShowsTypedPlaces_AndNoAgeCategoryPlaces()
    {
        // Arrange
        await SeedMeetAsync(calcPlaces: false);
        await SetPlaceAsync(_juniorParticipationId, 1);
        await SetPlaceAsync(_firstOpenParticipationId, 2);
        await SetPlaceAsync(_secondOpenParticipationId, 3);

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        participations.ShouldSatisfyAllConditions(
            () => participations.Select(p => p.AgeCategoryPlace).ShouldBe([null, null, null]),
            () => participations.Single(p => p.ParticipationId == _juniorParticipationId).Rank.ShouldBe(1),
            () => participations.Single(p => p.ParticipationId == _firstOpenParticipationId).Rank.ShouldBe(2),
            () => participations.Single(p => p.ParticipationId == _secondOpenParticipationId).Rank.ShouldBe(3));
    }

    private async Task SeedMeetAsync(bool calcPlaces)
    {
        CreateMeetCommand meetCommand = new CreateMeetCommandBuilder()
            .WithStartDate(MeetDate)
            .WithResultModeId(OpenAndAgeClasses)
            .WithCalcPlaces(calcPlaces)
            .WithShowTeamPoints(false)
            .Build();

        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(
            "/meets", meetCommand, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();

        _meetSlug = createResponse.Headers.Location!.ToString().TrimStart('/');

        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{_meetSlug}", CancellationToken.None);
        _meetId = details!.MeetId;

        // All three weigh in for the 105 kg class.
        _firstOpenParticipationId = await AddLifterAsync("Bjarni", OpenBirthDate, "open", 103.2m);
        _secondOpenParticipationId = await AddLifterAsync("Asgeir", OpenBirthDate, "open", 102.1m);
        _juniorParticipationId = await AddLifterAsync("Gunnar", JuniorBirthDate, "junior", 101.5m);

        await RecordFullTotalAsync(_firstOpenParticipationId, 260.0m, 170.0m, 275.0m);
        await RecordFullTotalAsync(_secondOpenParticipationId, 240.0m, 162.5m, 260.0m);
        await RecordFullTotalAsync(_juniorParticipationId, 220.0m, 150.0m, 250.0m);
    }

    private async Task<int> AddLifterAsync(string firstName, DateOnly dateOfBirth, string ageCategorySlug, decimal bodyWeight)
    {
        string lastName = $"Combined{_suffix}";
        CreateAthleteCommand athleteCommand = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithDateOfBirth(dateOfBirth)
            .Build();

        HttpResponseMessage athleteResponse = await _authorizedHttpClient.PostAsJsonAsync(
            "/athletes", athleteCommand, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();

        string athleteSlug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(athleteSlug);

        AddParticipantCommand participantCommand = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(bodyWeight)
            .WithAgeCategorySlug(ageCategorySlug)
            .Build();

        HttpResponseMessage participantResponse = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{_meetId}/participants", participantCommand, CancellationToken.None);
        participantResponse.EnsureSuccessStatusCode();

        AddParticipantResponse? added = await participantResponse.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        _participationIds.Add(added!.ParticipationId);

        return added.ParticipationId;
    }

    private async Task SetPlaceAsync(int participationId, int place)
    {
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{_meetId}/participants/{participationId}/place",
            new SetPlaceCommand(place),
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private async Task RecordFullTotalAsync(int participationId, decimal squat, decimal bench, decimal deadlift)
    {
        await RecordAttemptAsync(participationId, Discipline.Squat, 1, squat, true);
        await RecordAttemptAsync(participationId, Discipline.Bench, 1, bench, true);
        await RecordAttemptAsync(participationId, Discipline.Deadlift, 1, deadlift, true);
    }

    private async Task RecordAttemptAsync(int participationId, Discipline discipline, int round, decimal weight, bool good)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .WithGood(good)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{_meetId}/participants/{participationId}/attempts/{(int)discipline}/{round}",
            command,
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}
