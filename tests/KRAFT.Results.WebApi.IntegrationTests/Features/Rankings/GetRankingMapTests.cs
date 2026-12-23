using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Rankings;

[Collection(nameof(RankingsCollection))]
public sealed class GetRankingMapTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/rankings/map";
    private const int MeetYear = 2021;
    private const decimal ManBodyWeight = 82.5m;
    private const decimal WomanBodyWeight = 61.3m;

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private string _hiddenMeetSlug = string.Empty;
    private string _manSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        _manSlug = await CreateAthleteAsync("MapM", "m");
        string womanSlug = await CreateAthleteAsync("MapF", "f");
        string hiddenSlug = await CreateAthleteAsync("MapH", "m");

        (int meetId, _) = await CreateMeetAsync(new DateOnly(MeetYear, 5, 1));
        (int hiddenMeetId, _hiddenMeetSlug) = await CreateMeetAsync(new DateOnly(MeetYear, 8, 1));

        await AddLifterAsync(meetId, _manSlug, ManBodyWeight, 220m, 150m, 260m);
        await AddLifterAsync(meetId, womanSlug, WomanBodyWeight, 140m, 80m, 170m);
        await AddLifterAsync(hiddenMeetId, hiddenSlug, 90m, 300m, 200m, 330m);
    }

    public async ValueTask DisposeAsync()
    {
        foreach ((int meetId, int participationId) in _participations)
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        foreach (string slug in _meetSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _httpClient.Dispose();
    }

    [Fact]
    public async Task ReturnsAMapPerGender_WomenFirst()
    {
        // Act
        RankingMapResponse? response = await _httpClient.GetFromJsonAsync<RankingMapResponse>(
            $"{Path}?year={MeetYear}&equipmentType=classic", CancellationToken.None);

        // Assert
        response!.Year.ShouldBe(MeetYear);
        response.Genders.Select(g => g.Gender).ShouldBe(["f", "m"]);
    }

    [Fact]
    public async Task ReturnsDotsWithTheListsRanksAndPoints()
    {
        // Arrange
        RankingsResponse? list = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"/rankings?year={MeetYear}&equipmentType=classic", CancellationToken.None);

        // Act
        RankingMapResponse? response = await _httpClient.GetFromJsonAsync<RankingMapResponse>(
            $"{Path}?year={MeetYear}&equipmentType=classic", CancellationToken.None);

        // Assert
        RankingMapDot dot = response!.Genders.Single(g => g.Gender == "m").Dots.Single(d => d.AthleteSlug == _manSlug);
        RankingEntry entry = list!.Entries.Items.Single(e => e.AthleteSlug == _manSlug);
        dot.Rank.ShouldBe(entry.Rank);
        dot.Result.ShouldBe(entry.Result);
        dot.BodyWeight.ShouldBe(ManBodyWeight);
        dot.IpfPoints.ShouldBe(entry.IpfPoints!.Value);
    }

    [Fact]
    public async Task FiltersByGender()
    {
        // Act
        RankingMapResponse? response = await _httpClient.GetFromJsonAsync<RankingMapResponse>(
            $"{Path}?year={MeetYear}&equipmentType=classic&gender=f", CancellationToken.None);

        // Assert
        response!.Genders.ShouldHaveSingleItem().Gender.ShouldBe("f");
    }

    [Fact]
    public async Task LeavesOutResults_WhenMeetHidesBodyWeight()
    {
        // Arrange
        await fixture.ExecuteSqlAsync($"UPDATE Meets SET ShowBodyWeight = 0 WHERE Slug = {_hiddenMeetSlug}");

        // Act
        RankingMapResponse? response = await _httpClient.GetFromJsonAsync<RankingMapResponse>(
            $"{Path}?year={MeetYear}&equipmentType=classic&gender=m", CancellationToken.None);

        // Assert
        RankingMapDot dot = response!.Genders.ShouldHaveSingleItem().Dots.ShouldHaveSingleItem();
        dot.AthleteSlug.ShouldBe(_manSlug);
        dot.Rank.ShouldBe(2);
    }

    [Fact]
    public async Task DrawsLinesOf40To100Points_ForTheTotal_PaddedAroundASingleLifter()
    {
        // Act
        RankingMapResponse? response = await _httpClient.GetFromJsonAsync<RankingMapResponse>(
            $"{Path}?year={MeetYear}&equipmentType=classic&gender=f", CancellationToken.None);

        // Assert
        IReadOnlyList<EqualPointsLine> lines = response!.Genders.ShouldHaveSingleItem().Lines;
        lines.Select(l => l.Points).ShouldBe([40, 60, 80, 100]);
        lines[0].Path[0].BodyWeight.ShouldBe(50m);
        lines[0].Path[^1].BodyWeight.ShouldBe(80m);
    }

    [Fact]
    public async Task DrawsLinesOf20To40Points_ForSquat()
    {
        // Act
        RankingMapResponse? response = await _httpClient.GetFromJsonAsync<RankingMapResponse>(
            $"{Path}?year={MeetYear}&equipmentType=classic&discipline=squat&gender=m", CancellationToken.None);

        // Assert
        response!.Genders.ShouldHaveSingleItem().Lines.Select(l => l.Points).ShouldBe([20, 30, 40]);
    }

    [Fact]
    public async Task ScoresLinesWithTheEquipmentsFormula()
    {
        // Act
        RankingMapResponse? classic = await _httpClient.GetFromJsonAsync<RankingMapResponse>(
            $"{Path}?year={MeetYear}&equipmentType=classic&gender=m", CancellationToken.None);
        RankingMapResponse? equipped = await _httpClient.GetFromJsonAsync<RankingMapResponse>(
            $"{Path}?year={MeetYear}&equipmentType=equipped&gender=m", CancellationToken.None);

        // Assert
        classic!.Genders.ShouldNotBeEmpty();
        equipped!.Genders.ShouldBeEmpty();
    }

    [Fact]
    public async Task FiltersByTheEquipment_WhenEquipmentTypeIsPadded()
    {
        // Act
        RankingMapResponse? equipped = await _httpClient.GetFromJsonAsync<RankingMapResponse>(
            $"{Path}?year={MeetYear}&equipmentType=%20equipped%20&gender=m", CancellationToken.None);

        // Assert
        equipped!.Genders.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("all")]
    [InlineData("")]
    public async Task ReturnsBadRequest_WhenEquipmentTypeIsNotChosen(string equipmentType)
    {
        // Act
        HttpResponseMessage response = await _httpClient.GetAsync(
            $"{Path}?year={MeetYear}&equipmentType={equipmentType}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error!.Code.ShouldBe("Rankings.MapNeedsEquipment");
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenYearIsNotValid()
    {
        // Act
        HttpResponseMessage response = await _httpClient.GetAsync(
            $"{Path}?year=abc&equipmentType=classic", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error!.Code.ShouldBe("Rankings.InvalidYear");
    }

    private async Task<(int MeetId, string Slug)> CreateMeetAsync(DateOnly startDate)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithIsRaw(true)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? meetDetails = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);
        return (meetDetails!.MeetId, slug);
    }

    private async Task<string> CreateAthleteAsync(string prefix, string gender)
    {
        string firstName = $"{prefix}{_suffix}";
        string lastName = "Kort";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithGender(gender)
            .WithDateOfBirth(new DateOnly(1990, 1, 1))
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/athletes", command, CancellationToken.None);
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
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", command, CancellationToken.None);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(await response.Content.ReadAsStringAsync());
        }

        AddParticipantResponse? result = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = result!.ParticipationId;
        _participations.Add((meetId, participationId));

        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, squat);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, bench);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, deadlift);
    }

    private async Task RecordAttemptAsync(int meetId, int participationId, Discipline discipline, decimal weight)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .WithGood(true)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
    }
}
