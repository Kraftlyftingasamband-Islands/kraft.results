using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs;

[Collection(nameof(ClubsCollection))]
public sealed class GetClubSeasonTopLiftersTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/teams";
    private const int MenInSeason = 6;

    private static readonly int SeasonYear = DateTime.UtcNow.Year - 3;

    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<string> _clubSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _authorizedHttpClient = null!;
    private RecordComputationChannel _channel = null!;
    private string _clubSlug = string.Empty;
    private string _heavierWomanSlug = string.Empty;
    private string _lighterWomanSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_authorizedHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();

        int clubId;
        (_clubSlug, clubId) = await CreateClubAsync();
        int meetId = await CreateMeetAsync(new DateOnly(SeasonYear, 5, 1));

        for (int i = 0; i < MenInSeason; i++)
        {
            string slug = await CreateAthleteAsync($"Man{(char)('A' + i)}", "m", clubId);
            await AddFullTotalAsync(meetId, slug, clubId, 83m, 100m + (10m * i));
        }

        // IPF GL gives no points below 35 kg body weight for women, so both score 0 and tie on points.
        // The heavier lifter is entered first, so the earlier-participation rule alone would rank her first.
        _heavierWomanSlug = await CreateAthleteAsync("Heavier", "f", clubId);
        await AddFullTotalAsync(meetId, _heavierWomanSlug, clubId, 34m, 50m);
        _lighterWomanSlug = await CreateAthleteAsync("Lighter", "f", clubId);
        await AddFullTotalAsync(meetId, _lighterWomanSlug, clubId, 30m, 50m);
    }

    public async ValueTask DisposeAsync()
    {
        foreach ((int meetId, int participationId) in _participations)
        {
            await _authorizedHttpClient.DeleteAsync(
                $"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        await _channel.WaitUntilDrainedAsync(CancellationToken.None);

        foreach (string slug in _meetSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        foreach (string slug in _clubSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"{BasePath}/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _httpClient.Dispose();
    }

    [Fact]
    public async Task ListsAtMostFiveLiftersPerGender()
    {
        // Act
        ClubSeason season = await GetSeasonAsync();

        // Assert
        season.TopMen.Select(l => l.Total).ShouldBe([450m, 420m, 390m, 360m, 330m]);
    }

    [Fact]
    public async Task BreaksEqualPointsOnLowerBodyWeight_BeforeEarlierParticipation()
    {
        // Act
        ClubSeason season = await GetSeasonAsync();

        // Assert
        season.TopWomen.Select(l => l.AthleteSlug).ShouldBe([_lighterWomanSlug, _heavierWomanSlug]);
        season.TopWomen.Select(l => l.IpfPoints).ShouldBe([0m, 0m]);
    }

    private async Task<ClubSeason> GetSeasonAsync()
    {
        ClubSeason? season = await _httpClient.GetFromJsonAsync<ClubSeason>(
            $"{BasePath}/{_clubSlug}/seasons/{SeasonYear}", CancellationToken.None);

        return season.ShouldNotBeNull();
    }

    private async Task<(string Slug, int ClubId)> CreateClubAsync()
    {
        CreateClubCommand command = new CreateClubCommandBuilder().Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(BasePath, command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string location = response.Headers.Location!.ToString();
        int clubId = int.Parse(location.TrimStart('/'), System.Globalization.CultureInfo.InvariantCulture);

        List<ClubSummary>? clubs = await _authorizedHttpClient.GetFromJsonAsync<List<ClubSummary>>(BasePath, CancellationToken.None);
        ClubSummary club = clubs!.First(c => c.ShortTitle == command.TitleShort);
        _clubSlugs.Add(club.Slug);

        return (club.Slug, clubId);
    }

    private async Task<string> CreateAthleteAsync(string prefix, string gender, int clubId)
    {
        string firstName = $"{prefix}{_suffix}";
        string lastName = "Toplist";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithGender(gender)
            .WithDateOfBirth(new DateOnly(1990, 1, 1))
            .WithClubId(clubId)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> CreateMeetAsync(DateOnly startDate)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithIsRaw(true)
            .WithPublishedResults(true)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? meetDetails = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{slug}", CancellationToken.None);

        return meetDetails!.MeetId;
    }

    private async Task AddFullTotalAsync(int meetId, string athleteSlug, int clubId, decimal bodyWeight, decimal liftWeight)
    {
        await ClubHistorySeeding.GiveClubAtMeetAsync(fixture, _authorizedHttpClient, athleteSlug, clubId, meetId);

        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(bodyWeight)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = result!.ParticipationId;
        _participations.Add((meetId, participationId));

        foreach (Discipline discipline in new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift })
        {
            RecordAttemptCommand attempt = new RecordAttemptCommandBuilder()
                .WithWeight(liftWeight)
                .Build();

            HttpResponseMessage attemptResponse = await _authorizedHttpClient.PutAsJsonAsync(
                $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
                attempt,
                CancellationToken.None);
            attemptResponse.EnsureSuccessStatusCode();
        }

        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }
}
