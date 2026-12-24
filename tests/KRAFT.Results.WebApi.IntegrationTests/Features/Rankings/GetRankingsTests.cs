using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Rankings;

[Collection(nameof(RankingsCollection))]
public sealed class GetRankingsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/rankings";
    private const int MeetYear = 2020;
    private const decimal P1Squat = 200.0m;
    private const decimal P1Bench = 130.0m;
    private const decimal P1Deadlift = 250.0m;
    private const decimal P2Squat = 180.0m;
    private const decimal P2Bench = 120.0m;
    private const decimal P2Deadlift = 230.0m;

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<int> _meetIds = [];
    private readonly List<string> _clubSlugs = [];
    private readonly Dictionary<int, (string Slug, string Title)> _meets = [];
    private string _clubShortTitle = string.Empty;
    private int _meet1Id;

    public async ValueTask InitializeAsync()
    {
        string athleteASlug = await CreateAthleteAsync("RnkA", "m");
        string athleteBSlug = await CreateAthleteAsync("RnkB", "m");

        int clubId = await CreateClubAsync();

        int meet1Id = await CreateMeetAndGetIdAsync(new DateOnly(MeetYear, 6, 1));
        int meet2Id = await CreateMeetAndGetIdAsync(new DateOnly(MeetYear, 9, 1));
        _meet1Id = meet1Id;

        // P1: athlete A in meet1, place 1 (computed), best result
        int p1Id = await AddParticipantAsync(meet1Id, athleteASlug, clubId);
        await RecordAttemptAsync(meet1Id, p1Id, Discipline.Squat, 1, P1Squat);
        await RecordAttemptAsync(meet1Id, p1Id, Discipline.Bench, 1, P1Bench);
        await RecordAttemptAsync(meet1Id, p1Id, Discipline.Deadlift, 1, P1Deadlift);

        // P2: athlete A in meet2, place 1 (computed), second-best result
        int p2Id = await AddParticipantAsync(meet2Id, athleteASlug);
        await RecordAttemptAsync(meet2Id, p2Id, Discipline.Squat, 1, P2Squat);
        await RecordAttemptAsync(meet2Id, p2Id, Discipline.Bench, 1, P2Bench);
        await RecordAttemptAsync(meet2Id, p2Id, Discipline.Deadlift, 1, P2Deadlift);

        // P3: athlete B in meet1, disqualified (3 failed squats trigger automatic DQ via ApplyResultInputs), place 0 (computed)
        int p3Id = await AddParticipantAsync(meet1Id, athleteBSlug);
        await RecordAttemptAsync(meet1Id, p3Id, Discipline.Squat, 1, 100.0m, good: false);
        await RecordAttemptAsync(meet1Id, p3Id, Discipline.Squat, 2, 100.0m, good: false);
        await RecordAttemptAsync(meet1Id, p3Id, Discipline.Squat, 3, 100.0m, good: false);
    }

    public async ValueTask DisposeAsync()
    {
        // Delete in FK order: Records → Attempts → Participations → Meets → Athletes
        if (_meetIds.Count > 0)
        {
            await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
            ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

            string meetIdList = string.Join(", ", _meetIds);
            string cleanupSql =
                $"""
                DELETE FROM Records WHERE AttemptId IN (
                    SELECT AttemptId FROM Attempts WHERE ParticipationId IN (
                        SELECT ParticipationId FROM Participations WHERE MeetId IN ({meetIdList})
                    )
                );
                DELETE FROM Attempts WHERE ParticipationId IN (
                    SELECT ParticipationId FROM Participations WHERE MeetId IN ({meetIdList})
                );
                DELETE FROM Participations WHERE MeetId IN ({meetIdList});
                """;

            await dbContext.Database.ExecuteSqlRawAsync(cleanupSql);
        }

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
            await _authorizedHttpClient.DeleteAsync($"/teams/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _httpClient.Dispose();
    }

    [Fact]
    public async Task ReturnsOk()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _httpClient.GetAsync(
            $"{Path}?year={MeetYear}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deserializes()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}", CancellationToken.None);

        // Assert
        response.ShouldNotBeNull();
        response.Entries.Items.ShouldNotBeNull();
    }

    [Fact]
    public async Task DefaultsToTotalDiscipline()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}", CancellationToken.None);

        // Assert — BodyWeight discriminates that a real seeded entry was returned
        response!.Entries.Items.ShouldNotBeEmpty();
        response.Entries.Items[0].BodyWeight.ShouldBe(80.5m);
        response.Entries.Items[0].IpfPoints.ShouldNotBeNull();
    }

    [Fact]
    public async Task FiltersByYear()
    {
        // Arrange
        int differentYear = MeetYear + 1;

        // Act
        RankingsResponse? matchingYear = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}", CancellationToken.None);
        RankingsResponse? differentYearResponse = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={differentYear}", CancellationToken.None);

        // Assert
        matchingYear!.Entries.Items.ShouldNotBeEmpty();
        differentYearResponse!.Entries.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReturnsEmpty_WhenYearHasNoData()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year=1900", CancellationToken.None);

        // Assert
        response!.Entries.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task FiltersByGender()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}&gender=m", CancellationToken.None);

        // Assert
        response!.Entries.Items.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task ReturnsEmpty_WhenGenderHasNoData()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}&gender=f", CancellationToken.None);

        // Assert
        response!.Entries.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task FiltersByEquipmentType()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}&equipmentType=classic", CancellationToken.None);

        // Assert
        response!.Entries.Items.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task ReturnsEmpty_WhenEquipmentTypeHasNoData()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}&equipmentType=equipped", CancellationToken.None);

        // Assert
        response!.Entries.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task FiltersByDiscipline_Squat()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}&discipline=squat", CancellationToken.None);

        // Assert — BodyWeight discriminates that a real seeded entry was returned
        response!.Entries.Items.ShouldNotBeEmpty();
        response.Entries.Items[0].BodyWeight.ShouldBe(80.5m);
        response.Entries.Items[0].IpfPoints.ShouldNotBeNull();
        response.Entries.Items[0].Result.ShouldBe(P1Squat);
    }

    [Fact]
    public async Task FiltersByDiscipline_Bench()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}&discipline=bench", CancellationToken.None);

        // Assert — BodyWeight discriminates that a real seeded entry was returned
        response!.Entries.Items.ShouldNotBeEmpty();
        response.Entries.Items[0].BodyWeight.ShouldBe(80.5m);
        response.Entries.Items[0].IpfPoints.ShouldNotBeNull();
        response.Entries.Items[0].Result.ShouldBe(P1Bench);
    }

    [Fact]
    public async Task FiltersByDiscipline_Deadlift()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}&discipline=deadlift", CancellationToken.None);

        // Assert — BodyWeight discriminates that a real seeded entry was returned
        response!.Entries.Items.ShouldNotBeEmpty();
        response.Entries.Items[0].BodyWeight.ShouldBe(80.5m);
        response.Entries.Items[0].IpfPoints.ShouldNotBeNull();
        response.Entries.Items[0].Result.ShouldBe(P1Deadlift);
    }

    [Fact]
    public async Task ExcludesDisqualified()
    {
        // Arrange — athlete B is DQ'd, only athlete A should appear

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}", CancellationToken.None);

        // Assert
        response!.Entries.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task ShowsBestResultPerAthlete()
    {
        // Arrange — athlete A has two non-DQ participations in separate meets

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}", CancellationToken.None);

        // Assert — grouping keeps only the best (highest calculated IPF points, P1 with 580 total)
        response!.Entries.Items.Count.ShouldBe(1);
        response.Entries.Items[0].IpfPoints.ShouldNotBeNull();
        response.Entries.Items[0].IpfPoints!.Value.ShouldBeGreaterThan(0m);
    }

    [Fact]
    public async Task OrdersByIpfPointsDescending()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}", CancellationToken.None);

        // Assert
        response!.Entries.Items.ShouldNotBeEmpty();
        response.Entries.Items[0].IpfPoints.ShouldNotBeNull();
        response.Entries.Items[0].IpfPoints!.Value.ShouldBeGreaterThan(0m);
        response.Entries.Items[0].Rank.ShouldBe(1);
    }

    [Fact]
    public async Task Paginates()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}&page=1&pageSize=1", CancellationToken.None);

        // Assert
        response!.Entries.Items.Count.ShouldBe(1);
        response.Entries.Page.ShouldBe(1);
        response.Entries.PageSize.ShouldBe(1);
    }

    [Fact]
    public async Task ReturnsEntryDetails()
    {
        // Arrange
        (string meetSlug, string meetTitle) = _meets[_meet1Id];

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}", CancellationToken.None);

        // Assert
        RankingEntry entry = response!.Entries.Items.ShouldHaveSingleItem();
        entry.Result.ShouldBe(P1Squat + P1Bench + P1Deadlift);
        entry.Club.ShouldBe(_clubShortTitle);
        entry.BirthYear.ShouldBe(1990);
        entry.IsClassic.ShouldBeTrue();
        entry.MeetSlug.ShouldBe(meetSlug);
        entry.MeetTitle.ShouldBe(meetTitle);
        entry.MeetDate.ShouldBe(new DateOnly(MeetYear, 6, 1));
        entry.ProfileImageFilename.ShouldBeNull();
    }

    [Fact]
    public async Task ReturnsRequestedYear()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}", CancellationToken.None);

        // Assert
        response!.Year.ShouldBe(MeetYear);
    }

    [Fact]
    public async Task ReturnsEveryYear_WhenYearIsAll()
    {
        // Arrange
        string athleteSlug = _athleteSlugs[0];

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year=all&gender=m&pageSize=100", CancellationToken.None);

        // Assert
        response!.Year.ShouldBeNull();
        response.Entries.TotalCount.ShouldBeGreaterThanOrEqualTo(1);
        int pages = (int)Math.Ceiling(response.Entries.TotalCount / 100d);
        bool found = response.Entries.Items.Any(e => e.AthleteSlug == athleteSlug);
        for (int page = 2; !found && page <= pages; page++)
        {
            RankingsResponse? next = await _httpClient.GetFromJsonAsync<RankingsResponse>(
                $"{Path}?year=all&gender=m&pageSize=100&page={page}", CancellationToken.None);
            found = next!.Entries.Items.Any(e => e.AthleteSlug == athleteSlug);
        }

        found.ShouldBeTrue();
    }

    [Fact]
    public async Task UsesSeasonYear_WhenYearIsLeftOut()
    {
        // Arrange — a meet with results earlier this year makes the current year the season year
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        int meetId = await CreateMeetAndGetIdAsync(today);
        int participationId = await AddParticipantAsync(meetId, _athleteSlugs[0]);
        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, 1, P1Squat);

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            Path, CancellationToken.None);

        // Assert
        response!.Year.ShouldBe(today.Year);
    }

    [Fact]
    public async Task ReturnsBadRequest_WhenYearIsNotValid()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _httpClient.GetAsync(
            $"{Path}?year=last-year", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error!.Code.ShouldBe("Rankings.InvalidYear");
    }

    [Fact]
    public async Task DoesNotFilterEquipment_WhenEquipmentTypeIsAll()
    {
        // Arrange

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}&equipmentType=all", CancellationToken.None);

        // Assert
        response!.Entries.Items.ShouldHaveSingleItem().IsClassic.ShouldBeTrue();
    }

    [Fact]
    public async Task LeavesOutBodyWeight_WhenMeetHidesBodyWeight()
    {
        // Arrange
        string meetSlug = _meets[_meet1Id].Slug;
        await fixture.ExecuteSqlAsync($"UPDATE Meets SET ShowBodyWeight = 0 WHERE Slug = {meetSlug}");

        // Act
        RankingsResponse? response = await _httpClient.GetFromJsonAsync<RankingsResponse>(
            $"{Path}?year={MeetYear}", CancellationToken.None);

        // Assert
        RankingEntry entry = response!.Entries.Items.ShouldHaveSingleItem();
        entry.MeetSlug.ShouldBe(meetSlug);
        entry.BodyWeight.ShouldBeNull();
        entry.IpfPoints.ShouldNotBeNull();
    }

    private async Task<int> CreateClubAsync()
    {
        CreateClubCommand command = new CreateClubCommandBuilder().Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/teams", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        int clubId = int.Parse(response.Headers.Location!.ToString().TrimStart('/'), System.Globalization.CultureInfo.InvariantCulture);

        List<ClubSummary>? clubs = await _authorizedHttpClient.GetFromJsonAsync<List<ClubSummary>>("/teams", CancellationToken.None);
        ClubSummary club = clubs!.First(c => c.ShortTitle == command.TitleShort);
        _clubSlugs.Add(club.Slug);
        _clubShortTitle = command.TitleShort;

        return clubId;
    }

    private async Task<int> CreateMeetAndGetIdAsync(DateOnly startDate)
    {
        string slug = await CreateMeetSlugAsync(startDate);

        MeetDetails? meetDetails = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{slug}", CancellationToken.None);

        int meetId = meetDetails!.MeetId;
        _meetIds.Add(meetId);
        _meets[meetId] = (slug, meetDetails.Title);
        return meetId;
    }

    private async Task<string> CreateMeetSlugAsync(DateOnly startDate)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithIsRaw(true)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);
        return slug;
    }

    private async Task<string> CreateAthleteAsync(string prefix, string gender)
    {
        string firstName = $"{prefix}{_suffix}";
        string lastName = "Rk";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithGender(gender)
            .WithDateOfBirth(new DateOnly(1990, 1, 1))
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> AddParticipantAsync(int meetId, string athleteSlug, int? clubId = null)
    {
        await ClubHistorySeeding.GiveClubAtMeetAsync(fixture, _authorizedHttpClient, athleteSlug, clubId, meetId);

        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(80.5m)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);

        return result!.ParticipationId;
    }

    private async Task RecordAttemptAsync(int meetId, int participationId, Discipline discipline, int round, decimal weight, bool good = true)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .WithGood(good)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/{round}",
            command,
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
    }
}
