using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.TeamCompetition;

[Collection(nameof(TeamCompetitionCollection))]
public sealed class GetTeamCompetitionYearsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/team-competition/years";
    private const decimal MenBodyWeight = 82.0m;
    private const decimal WomenBodyWeight = 60.0m;
    private const int CombinedYear = 2014;
    private const int SharedWinYear = 2024;
    private const int SplitYear = 2025;

    // A season after the current one is never final (DOMAIN.md § Final team competition season).
    private static readonly int NextYear = DateTime.UtcNow.Year + 1;

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly string _alphaShortCode = UniqueShortCode.Next();
    private readonly string _betaShortCode = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<string> _clubSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];

    private string _alphaTeamName = string.Empty;
    private string _betaTeamName = string.Empty;

    public async ValueTask InitializeAsync()
    {
        _alphaTeamName = $"Alpha{_suffix}";
        int alphaClubId = await CreateClubAsync(_alphaTeamName, _alphaShortCode);
        _betaTeamName = $"Beta{_suffix}";
        int betaClubId = await CreateClubAsync(_betaTeamName, _betaShortCode);

        string alphaMale = await CreateAthleteAsync("AlphaM", "m");
        string betaMale = await CreateAthleteAsync("BetaM", "m");
        string alphaFemale = await CreateAthleteAsync("AlphaF", "f");
        string betaFemale = await CreateAthleteAsync("BetaF", "f");

        await WinAloneAsync(new DateOnly(CombinedYear, 6, 1), alphaMale, alphaClubId);

        // Alpha and Beta each win one meet alone: equal totals and equal tie-breaks share first place.
        await WinAloneAsync(new DateOnly(SharedWinYear, 3, 1), alphaMale, alphaClubId);
        await WinAloneAsync(new DateOnly(SharedWinYear, 6, 1), betaMale, betaClubId);

        int splitMeetId = await CreateMeetAndGetIdAsync(new DateOnly(SplitYear, 6, 1));
        await WinAsync(splitMeetId, alphaMale, alphaClubId, MenBodyWeight);
        await WinAsync(splitMeetId, betaFemale, betaClubId, WomenBodyWeight);

        int nextYearMeetId = await CreateMeetAndGetIdAsync(new DateOnly(NextYear, 6, 1));
        await WinAsync(nextYearMeetId, alphaFemale, alphaClubId, WomenBodyWeight);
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

        foreach (string slug in _clubSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/teams/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _httpClient.Dispose();
    }

    [Fact]
    public async Task ListsEachYearWithTeamPoints_InAscendingOrder()
    {
        // Arrange

        // Act
        TeamCompetitionYears? response = await _httpClient.GetFromJsonAsync<TeamCompetitionYears>(Path, CancellationToken.None);

        // Assert
        response!.Years.Select(y => y.Year).ShouldBe([CombinedYear, SharedWinYear, SplitYear, NextYear]);
    }

    [Fact]
    public async Task GivesTheCombinedWinner_BeforeTheGenderSplit()
    {
        // Arrange

        // Act
        TeamCompetitionYears? response = await _httpClient.GetFromJsonAsync<TeamCompetitionYears>(Path, CancellationToken.None);

        // Assert
        TeamCompetitionYear year = response!.Years.Single(y => y.Year == CombinedYear);
        year.Combined.Select(w => w.TeamName).ShouldBe([_alphaTeamName]);
        year.Women.ShouldBeEmpty();
        year.Men.ShouldBeEmpty();
    }

    [Fact]
    public async Task GivesTheWomenAndMenWinners_FromTheGenderSplit()
    {
        // Arrange

        // Act
        TeamCompetitionYears? response = await _httpClient.GetFromJsonAsync<TeamCompetitionYears>(Path, CancellationToken.None);

        // Assert
        TeamCompetitionYear year = response!.Years.Single(y => y.Year == SplitYear);
        year.Women.Select(w => w.TeamName).ShouldBe([_betaTeamName]);
        year.Men.Select(w => w.TeamName).ShouldBe([_alphaTeamName]);
        year.Combined.ShouldBeEmpty();
    }

    [Fact]
    public async Task GivesEveryClubRankedFirst_WhenTheWinIsShared()
    {
        // Arrange

        // Act
        TeamCompetitionYears? response = await _httpClient.GetFromJsonAsync<TeamCompetitionYears>(Path, CancellationToken.None);

        // Assert
        TeamCompetitionYear year = response!.Years.Single(y => y.Year == SharedWinYear);
        year.Men.Select(w => w.TeamName).ShouldBe([_alphaTeamName, _betaTeamName], ignoreOrder: true);
    }

    [Fact]
    public async Task GivesTheWinnersClubIdentity()
    {
        // Arrange

        // Act
        TeamCompetitionYears? response = await _httpClient.GetFromJsonAsync<TeamCompetitionYears>(Path, CancellationToken.None);

        // Assert
        TeamCompetitionWinner winner = response!.Years.Single(y => y.Year == CombinedYear).Combined.Single();
        (winner.TeamTitleShort, winner.TeamSlug).ShouldBe((_alphaShortCode, Slug.Create(_alphaTeamName)));
    }

    [Fact]
    public async Task GivesNoWinners_WhenTheSeasonIsNotFinal()
    {
        // Arrange

        // Act
        TeamCompetitionYears? response = await _httpClient.GetFromJsonAsync<TeamCompetitionYears>(Path, CancellationToken.None);

        // Assert
        TeamCompetitionYear year = response!.Years.Single(y => y.Year == NextYear);
        year.IsFinal.ShouldBeFalse();
        (year.Women.Count + year.Men.Count + year.Combined.Count).ShouldBe(0);
    }

    [Fact]
    public async Task MarksAPastSeason_AsFinal()
    {
        // Arrange

        // Act
        TeamCompetitionYears? response = await _httpClient.GetFromJsonAsync<TeamCompetitionYears>(Path, CancellationToken.None);

        // Assert
        response!.Years.Single(y => y.Year == SplitYear).IsFinal.ShouldBeTrue();
    }

    [Fact]
    public async Task DefaultSeason_IsTheLatestYearWithTeamPoints()
    {
        // Arrange

        // Act
        TeamCompetitionResponse? response = await _httpClient.GetFromJsonAsync<TeamCompetitionResponse>("/team-competition", CancellationToken.None);

        // Assert
        response!.Year.ShouldBe(NextYear);
        response.Women.Select(s => s.TeamName).ShouldBe([_alphaTeamName]);
    }

    private async Task WinAloneAsync(DateOnly startDate, string athleteSlug, int clubId)
    {
        int meetId = await CreateMeetAndGetIdAsync(startDate);
        await WinAsync(meetId, athleteSlug, clubId, MenBodyWeight);
    }

    private async Task WinAsync(int meetId, string athleteSlug, int clubId, decimal bodyWeight)
    {
        int participationId = await AddParticipantAsync(meetId, athleteSlug, clubId, bodyWeight);
        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, 100.0m);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, 100.0m);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, 100.0m);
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

    private async Task<int> CreateClubAsync(string title, string titleShort)
    {
        CreateClubCommand command = new CreateClubCommandBuilder()
            .WithTitle(title)
            .WithTitleShort(titleShort)
            .WithTitleFull(title)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/teams", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        _clubSlugs.Add(Slug.Create(title));

        string location = response.Headers.Location!.ToString().TrimStart('/');
        return int.Parse(location, System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<int> CreateMeetAndGetIdAsync(DateOnly startDate)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithPublishedResults(true)
            .WithIsInTeamCompetition(true)
            .WithShowTeamPoints(true)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? meetDetails = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);
        return meetDetails!.MeetId;
    }

    private async Task<string> CreateAthleteAsync(string prefix, string gender)
    {
        string firstName = $"{prefix}{_suffix}";
        const string LastName = "Tc";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(LastName)
            .WithGender(gender)
            .WithDateOfBirth(new DateOnly(1990, 1, 1))
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{firstName} {LastName}");
        _athleteSlugs.Add(slug);
        return slug;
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

        AddParticipantResponse? result = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = result!.ParticipationId;
        _participations.Add((meetId, participationId));
        return participationId;
    }
}
