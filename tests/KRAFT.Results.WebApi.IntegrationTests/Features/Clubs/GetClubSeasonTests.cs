using System.Net;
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
public sealed class GetClubSeasonTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/teams";

    private static readonly int SeasonYear = DateTime.UtcNow.Year - 3;
    private static readonly int EarlierYear = SeasonYear - 2;
    private static readonly int OtherClubYear = SeasonYear - 1;

    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<string> _clubSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _authorizedHttpClient = null!;
    private RecordComputationChannel _channel = null!;
    private string _clubSlug = string.Empty;
    private string _classicMeetSlug = string.Empty;
    private int _classicMeetId;
    private int _equippedMeetId;
    private int _benchMeetId;
    private string _strongWomanSlug = string.Empty;
    private string _tiedSecondSlug = string.Empty;
    private string _tiedFirstSlug = string.Empty;
    private string _manSlug = string.Empty;
    private string _equippedManSlug = string.Empty;
    private string _bombedOutSlug = string.Empty;
    private string _transferredInSlug = string.Empty;
    private string _transferredOutSlug = string.Empty;
    private string _unpublishedSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_authorizedHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();

        int clubId;
        (_clubSlug, clubId) = await CreateClubAsync();
        (_, int otherClubId) = await CreateClubAsync();

        _strongWomanSlug = await CreateAthleteAsync("Strong", "f", clubId);
        _tiedSecondSlug = await CreateAthleteAsync("Ada", "f", clubId);
        _tiedFirstSlug = await CreateAthleteAsync("Zed", "f", clubId);
        _manSlug = await CreateAthleteAsync("Man", "m", clubId);
        _equippedManSlug = await CreateAthleteAsync("Equipped", "m", clubId);
        _bombedOutSlug = await CreateAthleteAsync("Bombed", "m", clubId);
        _transferredInSlug = await CreateAthleteAsync("Transferred", "m", otherClubId);
        _transferredOutSlug = await CreateAthleteAsync("Left", "m", clubId);
        _unpublishedSlug = await CreateAthleteAsync("Hidden", "m", clubId);

        DateOnly seasonDate = new(SeasonYear, 5, 1);
        (_classicMeetSlug, _classicMeetId) = await CreateMeetAsync(seasonDate, isRaw: true);
        (_, _equippedMeetId) = await CreateMeetAsync(seasonDate, isRaw: false);
        (_, _benchMeetId) = await CreateMeetAsync(new DateOnly(SeasonYear, 3, 1), isRaw: true, meetTypeId: 2);
        (_, int unpublishedMeetId) = await CreateMeetAsync(new DateOnly(SeasonYear, 9, 1), isRaw: true, publishedResults: false);
        (_, int earlierMeetId) = await CreateMeetAsync(new DateOnly(EarlierYear, 5, 1), isRaw: true);
        (_, int otherClubMeetId) = await CreateMeetAsync(new DateOnly(OtherClubYear, 5, 1), isRaw: true);

        // Same total and body weight gives equal points; the earlier participation wins the tie.
        await AddFullTotalAsync(_classicMeetId, _strongWomanSlug, clubId, 63m, 150m);
        await AddFullTotalAsync(_classicMeetId, _tiedFirstSlug, clubId, 63m, 120m);
        await AddFullTotalAsync(_classicMeetId, _tiedSecondSlug, clubId, 63m, 120m);
        await AddFullTotalAsync(_classicMeetId, _manSlug, clubId, 83m, 200m);
        await AddFullTotalAsync(_classicMeetId, _transferredInSlug, clubId, 83m, 180m);
        await AddSquatOnlyAsync(_classicMeetId, _bombedOutSlug, clubId);
        await AddFullTotalAsync(_equippedMeetId, _equippedManSlug, clubId, 83m, 250m);
        await AddBenchAsync(_benchMeetId, _manSlug, clubId, 150m);
        await AddFullTotalAsync(unpublishedMeetId, _unpublishedSlug, clubId, 83m, 300m);
        await AddFullTotalAsync(earlierMeetId, _manSlug, clubId, 83m, 100m);
        await AddFullTotalAsync(otherClubMeetId, _transferredOutSlug, otherClubId, 83m, 100m);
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
    public async Task ReturnsNotFound_WhenClubDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await _httpClient.GetAsync(
            $"{BasePath}/{Guid.NewGuid()}/seasons/{SeasonYear}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ReturnsEmptySeason_WhenClubHasNoResultsInYear()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(SeasonYear + 1);

        // Assert
        season.Year.ShouldBe(SeasonYear + 1);
        season.TopWomen.ShouldBeEmpty();
        season.TopMen.ShouldBeEmpty();
        season.Meets.ShouldBeEmpty();
    }

    [Fact]
    public async Task DetailsListResultYearsNewestFirst_OnlyFromResultsRecordedForClub()
    {
        // Act
        ClubDetails? details = await _httpClient.GetFromJsonAsync<ClubDetails>(
            $"{BasePath}/{_clubSlug}", CancellationToken.None);

        // Assert
        details.ShouldNotBeNull().SeasonYears.Select(y => y.Year).ShouldBe([SeasonYear, EarlierYear]);
    }

    [Fact]
    public async Task DetailsCountDistinctAthletesPerYear_FromPublishedClubResultsOnly()
    {
        // Act
        ClubDetails? details = await _httpClient.GetFromJsonAsync<ClubDetails>(
            $"{BasePath}/{_clubSlug}", CancellationToken.None);

        // Assert
        details.ShouldNotBeNull().SeasonYears.ShouldBe([
            new ClubSeasonYear(SeasonYear, 7, false),
            new ClubSeasonYear(EarlierYear, 1, false),
        ]);
    }

    [Fact]
    public async Task ListsMeetsWithClubResults_NewestFirst_ByDateThenMeetId()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(SeasonYear);

        // Assert
        season.Meets.Select(m => m.MeetId).ShouldBe([
            Math.Max(_classicMeetId, _equippedMeetId),
            Math.Min(_classicMeetId, _equippedMeetId),
            _benchMeetId,
        ]);
    }

    [Fact]
    public async Task CountsClubLifters_AndMedalsFromNonDisqualifiedPlaces()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(SeasonYear);

        // Assert
        ClubSeasonMeet meet = season.Meets.Single(m => m.MeetId == _classicMeetId);
        meet.AthleteCount.ShouldBe(6);
        meet.GoldCount.ShouldBe(2);
        (meet.SilverCount + meet.BronzeCount).ShouldBe(3);
        meet.IsPowerlifting.ShouldBeTrue();
    }

    [Fact]
    public async Task MarksBenchMeetAsNotPowerlifting()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(SeasonYear);

        // Assert
        season.Meets.Single(m => m.MeetId == _benchMeetId).IsPowerlifting.ShouldBeFalse();
    }

    [Fact]
    public async Task IncludesLifterWhoCompetedForClub_ThoughNowMemberOfAnotherClub()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(SeasonYear);

        // Assert
        season.Meets.Single(m => m.MeetId == _classicMeetId).Results
            .ShouldContain(r => r.AthleteSlug == _transferredInSlug);
        season.TopMen.ShouldContain(l => l.AthleteSlug == _transferredInSlug);
    }

    [Fact]
    public async Task LeavesOutUnpublishedMeets()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(SeasonYear);

        // Assert
        season.Meets.SelectMany(m => m.Results).ShouldNotContain(r => r.AthleteSlug == _unpublishedSlug);
        season.TopMen.ShouldNotContain(l => l.AthleteSlug == _unpublishedSlug);
    }

    [Fact]
    public async Task ListsDisqualifiedLifterLast()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(SeasonYear);

        // Assert
        ClubSeasonResult last = season.Meets.Single(m => m.MeetId == _classicMeetId).Results[^1];
        last.AthleteSlug.ShouldBe(_bombedOutSlug);
        last.Disqualified.ShouldBeTrue();
    }

    [Fact]
    public async Task ReturnsSamePlaceTotalAndPoints_AsMeetParticipations()
    {
        // Arrange
        List<MeetParticipation>? meetParticipations = await _httpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_classicMeetSlug}/participations", CancellationToken.None);

        // Act
        ClubSeason season = await GetSeasonAsync(SeasonYear);

        // Assert
        IReadOnlyList<ClubSeasonResult> results = season.Meets.Single(m => m.MeetId == _classicMeetId).Results;
        results.Select(r => (r.ParticipationId, r.Rank, r.Total, r.IpfPoints)).ShouldBe(
            meetParticipations.ShouldNotBeNull().Select(p => (p.ParticipationId, p.Rank, p.Total, p.IpfPoints)));
    }

    [Fact]
    public async Task RanksWomenByClassicPoints_BreakingTiesOnEarlierParticipation()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(SeasonYear);

        // Assert
        season.TopWomen.Select(l => l.AthleteSlug).ShouldBe([_strongWomanSlug, _tiedFirstSlug, _tiedSecondSlug]);
        season.TopWomen[0].Total.ShouldBe(450m);
        season.TopWomen[0].IpfPoints.ShouldBeGreaterThan(0m);
    }

    [Fact]
    public async Task RanksMenFromClassicPowerliftingOnly_OncePerAthlete()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(SeasonYear);

        // Assert
        season.TopMen.Select(l => l.AthleteSlug).ShouldBe([_manSlug, _transferredInSlug]);
        season.TopMen[0].Total.ShouldBe(600m);
    }

    private async Task<ClubSeason> GetSeasonAsync(int year)
    {
        ClubSeason? season = await _httpClient.GetFromJsonAsync<ClubSeason>(
            $"{BasePath}/{_clubSlug}/seasons/{year}", CancellationToken.None);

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
        string lastName = "Season";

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

    private async Task<(string Slug, int MeetId)> CreateMeetAsync(DateOnly startDate, bool isRaw, bool publishedResults = true, int? meetTypeId = null)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithIsRaw(isRaw)
            .WithMeetTypeId(meetTypeId)
            .WithPublishedResults(publishedResults)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? meetDetails = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{slug}", CancellationToken.None);

        return (slug, meetDetails!.MeetId);
    }

    private async Task<int> AddParticipantAsync(int meetId, string athleteSlug, int clubId, decimal bodyWeight)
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

        _participations.Add((meetId, result!.ParticipationId));
        return result.ParticipationId;
    }

    private async Task AddFullTotalAsync(int meetId, string athleteSlug, int clubId, decimal bodyWeight, decimal liftWeight)
    {
        int participationId = await AddParticipantAsync(meetId, athleteSlug, clubId, bodyWeight);

        foreach (Discipline discipline in new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift })
        {
            await RecordAttemptAsync(meetId, participationId, discipline, liftWeight);
        }

        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task AddSquatOnlyAsync(int meetId, string athleteSlug, int clubId)
    {
        int participationId = await AddParticipantAsync(meetId, athleteSlug, clubId, 83m);
        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, 100m);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task AddBenchAsync(int meetId, string athleteSlug, int clubId, decimal weight)
    {
        int participationId = await AddParticipantAsync(meetId, athleteSlug, clubId, 83m);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, weight);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task RecordAttemptAsync(int meetId, int participationId, Discipline discipline, decimal weight)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }
}
