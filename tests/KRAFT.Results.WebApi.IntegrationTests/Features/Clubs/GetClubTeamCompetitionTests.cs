using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs;

[Collection(nameof(ClubsCollection))]
public sealed class GetClubTeamCompetitionTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/teams";
    private const int CombinedYear = 2014;

    private static readonly int CurrentYear = DateTime.UtcNow.Year;
    private static readonly int SplitYear = CurrentYear - 4;
    private static readonly int UnrankedYear = CurrentYear - 5;

    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<string> _clubSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _authorizedHttpClient = null!;
    private RecordComputationChannel _channel = null!;
    private string _clubSlug = string.Empty;
    private string _laterCurrentYearMeetSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_authorizedHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();

        int clubId;
        (_clubSlug, clubId) = await CreateClubAsync();
        (_, int rivalId) = await CreateClubAsync();

        string woman = await CreateAthleteAsync("Woman", "f", clubId);
        string rivalWoman = await CreateAthleteAsync("RivalWoman", "f", rivalId);
        string man = await CreateAthleteAsync("Man", "m", clubId);
        string rivalMan = await CreateAthleteAsync("RivalMan", "m", rivalId);

        // Split year: the club leads the women, only the rival has men.
        (_, int splitMeetId) = await CreateMeetAsync(new DateOnly(SplitYear, 5, 1), isInTeamCompetition: true);
        await AddFullTotalAsync(splitMeetId, woman, clubId, 63m, 100m);
        await AddFullTotalAsync(splitMeetId, rivalWoman, rivalId, 63m, 90m);
        await AddFullTotalAsync(splitMeetId, rivalMan, rivalId, 83m, 100m);

        // Combined year: the rival wins, the club is second.
        (_, int combinedMeetId) = await CreateMeetAsync(new DateOnly(CombinedYear, 5, 1), isInTeamCompetition: true);
        await AddFullTotalAsync(combinedMeetId, rivalMan, rivalId, 83m, 100m);
        await AddFullTotalAsync(combinedMeetId, man, clubId, 83m, 90m);

        // A year with results but no team competition meet.
        (_, int unrankedMeetId) = await CreateMeetAsync(new DateOnly(UnrankedYear, 5, 1), isInTeamCompetition: false);
        await AddFullTotalAsync(unrankedMeetId, woman, clubId, 63m, 100m);

        // Current year: the club leads, but a later team competition meet has no results yet.
        (_, int currentMeetId) = await CreateMeetAsync(new DateOnly(CurrentYear, 1, 1), isInTeamCompetition: true);
        await AddFullTotalAsync(currentMeetId, man, clubId, 83m, 100m);
        (_laterCurrentYearMeetSlug, _) = await CreateMeetAsync(new DateOnly(CurrentYear, 12, 31), isInTeamCompetition: true);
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
    public async Task SeasonStandings_HoldOnlyTheGenderTheClubIsRankedIn()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(SplitYear);

        // Assert
        season.Standings.ShouldBe([new ClubSeasonStanding(ClubSeasonStanding.Women, 1, 2, 12)]);
    }

    [Fact]
    public async Task SeasonStandings_MatchTeamCompetitionPage()
    {
        // Arrange
        TeamCompetitionResponse? page = await _httpClient.GetFromJsonAsync<TeamCompetitionResponse>(
            $"/team-competition/{SplitYear}", CancellationToken.None);
        TeamCompetitionStanding women = page.ShouldNotBeNull().Women.Single(s => s.TeamSlug == _clubSlug);

        // Act
        ClubSeason season = await GetSeasonAsync(SplitYear);

        // Assert
        ClubSeasonStanding standing = season.Standings.ShouldHaveSingleItem();
        (standing.Rank, standing.Points, standing.RankedClubCount).ShouldBe((women.Rank, women.TotalPoints, page.Women.Count));
    }

    [Fact]
    public async Task SeasonStandings_HoldOneCombinedEntry_BeforeGenderSplit()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(CombinedYear);

        // Assert
        season.Standings.ShouldBe([new ClubSeasonStanding(ClubSeasonStanding.Combined, 2, 2, 9)]);
    }

    [Fact]
    public async Task SeasonStandings_AreEmpty_WhenClubHasNoRank()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(UnrankedYear);

        // Assert
        season.Meets.ShouldNotBeEmpty();
        season.Standings.ShouldBeEmpty();
    }

    [Fact]
    public async Task Season_CountsAthletesMeetsAndMedals()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(SplitYear);

        // Assert
        (season.AthleteCount, season.MeetCount, season.Gold, season.Silver, season.Bronze).ShouldBe((1, 1, 1, 0, 0));
    }

    [Fact]
    public async Task Season_HasNoCountsOrStandings_ForYearWithoutResults()
    {
        // Act
        ClubSeason season = await GetSeasonAsync(SplitYear + 1);

        // Assert
        (season.AthleteCount, season.MeetCount, season.Gold, season.Silver, season.Bronze).ShouldBe((0, 0, 0, 0, 0));
        season.Standings.ShouldBeEmpty();
    }

    [Fact]
    public async Task Details_FlagWinner_OnlyForFinalSeasonsWhereClubIsFirst()
    {
        // Act
        ClubDetails details = await GetDetailsAsync();

        // Assert
        details.SeasonYears.Select(y => (y.Year, y.IsTeamCompetitionWinner)).ShouldBe([
            (CurrentYear, false),
            (SplitYear, true),
            (UnrankedYear, false),
            (CombinedYear, false),
        ]);
    }

    [Fact]
    public async Task Details_LeadingClubHasRankButNoWin_WhileLaterTeamCompetitionMeetLacksResults()
    {
        // Act
        ClubDetails details = await GetDetailsAsync();
        ClubSeason season = await GetSeasonAsync(CurrentYear);

        // Assert
        season.Standings.ShouldBe([new ClubSeasonStanding(ClubSeasonStanding.Men, 1, 1, 12)]);
        details.SeasonYears.Single(y => y.Year == CurrentYear).IsTeamCompetitionWinner.ShouldBeFalse();
    }

    [Fact]
    public async Task Details_FlagCurrentYearWinner_WhenLatestTeamCompetitionMeetHasPublishedResults()
    {
        // Arrange
        HttpResponseMessage response = await _authorizedHttpClient.DeleteAsync(
            $"/meets/{_laterCurrentYearMeetSlug}", CancellationToken.None);
        response.EnsureSuccessStatusCode();
        _meetSlugs.Remove(_laterCurrentYearMeetSlug);

        // Act
        ClubDetails details = await GetDetailsAsync();

        // Assert
        details.SeasonYears.Single(y => y.Year == CurrentYear).IsTeamCompetitionWinner.ShouldBeTrue();
    }

    private async Task<ClubDetails> GetDetailsAsync()
    {
        ClubDetails? details = await _httpClient.GetFromJsonAsync<ClubDetails>(
            $"{BasePath}/{_clubSlug}", CancellationToken.None);

        return details.ShouldNotBeNull();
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
        string lastName = "Team";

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

    private async Task<(string Slug, int MeetId)> CreateMeetAsync(DateOnly startDate, bool isInTeamCompetition)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithIsRaw(true)
            .WithIsInTeamCompetition(isInTeamCompetition)
            .WithShowTeamPoints(true)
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
