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
public sealed class GetClubsHistoryTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/teams";

    private static readonly int CurrentYear = DateTime.UtcNow.Year;
    private static readonly int PreviousYear = CurrentYear - 1;
    private static readonly int WinningYear = CurrentYear - 4;
    private static readonly int OldYear = CurrentYear - 6;

    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<string> _clubSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _authorizedHttpClient = null!;
    private RecordComputationChannel _channel = null!;
    private string _winnerSlug = string.Empty;
    private string _formerSlug = string.Empty;
    private string _memberlessSlug = string.Empty;
    private string _emptySlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_authorizedHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();

        int winnerId;
        int formerId;
        int memberlessId;
        (_winnerSlug, winnerId) = await CreateClubAsync();
        (_formerSlug, formerId) = await CreateClubAsync();
        (_memberlessSlug, memberlessId) = await CreateClubAsync();
        (_emptySlug, _) = await CreateClubAsync();

        string woman = await CreateAthleteAsync("Woman", "f", winnerId);
        string man = await CreateAthleteAsync("Man", "m", winnerId);
        string transferred = await CreateAthleteAsync("Moved", "m", winnerId);
        string formerWoman = await CreateAthleteAsync("Former", "f", formerId);

        // The winner leads the only table of a finished team competition season.
        int winningMeetId = await CreateMeetAsync(new DateOnly(WinningYear, 5, 1), isInTeamCompetition: true);
        await AddFullTotalAsync(winningMeetId, woman, winnerId, 63m, 100m);
        await AddFullTotalAsync(winningMeetId, formerWoman, formerId, 63m, 90m);

        int oldMeetId = await CreateMeetAsync(new DateOnly(OldYear, 5, 1), isInTeamCompetition: false);
        await AddFullTotalAsync(oldMeetId, man, winnerId, 83m, 100m);
        await AddFullTotalAsync(oldMeetId, formerWoman, formerId, 63m, 90m);

        int previousYearMeetId = await CreateMeetAsync(new DateOnly(PreviousYear, 5, 1), isInTeamCompetition: false);
        await AddFullTotalAsync(previousYearMeetId, woman, winnerId, 63m, 100m);

        // A member of the winner competed for another club, which has no members of its own.
        await AddFullTotalAsync(previousYearMeetId, transferred, memberlessId, 83m, 100m);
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
    public async Task SeasonYears_MatchClubPageTimeline_OldestFirst()
    {
        // Arrange
        ClubDetails? details = await _httpClient.GetFromJsonAsync<ClubDetails>(
            $"{BasePath}/{_winnerSlug}", CancellationToken.None);

        // Act
        ClubSummary club = await GetClubAsync(_winnerSlug);

        // Assert
        club.SeasonYears.ShouldBe(details.ShouldNotBeNull().SeasonYears.Reverse());
        club.SeasonYears.Select(y => (y.Year, y.AthleteCount, y.IsTeamCompetitionWinner)).ShouldBe([
            (OldYear, 1, false),
            (WinningYear, 1, true),
            (PreviousYear, 1, false),
        ]);
    }

    [Fact]
    public async Task CountsTeamCompetitionWins()
    {
        // Act
        ClubSummary winner = await GetClubAsync(_winnerSlug);
        ClubSummary former = await GetClubAsync(_formerSlug);

        // Assert
        (winner.TeamCompetitionWinCount, former.TeamCompetitionWinCount).ShouldBe((1, 0));
    }

    [Fact]
    public async Task IsActive_WhenClubHasResultsInPreviousYear()
    {
        // Act
        ClubSummary club = await GetClubAsync(_winnerSlug);

        // Assert
        club.IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task IsInactive_WhenClubLastHadResultsBeforePreviousYear()
    {
        // Act
        ClubSummary club = await GetClubAsync(_formerSlug);

        // Assert
        club.IsActive.ShouldBeFalse();
        club.SeasonYears.Select(y => y.Year).ShouldBe([OldYear, WinningYear]);
    }

    [Fact]
    public async Task CountsActiveMembers_ByResultsForAnyClub()
    {
        // Act
        ClubSummary club = await GetClubAsync(_winnerSlug);

        // Assert
        club.ActiveMemberCount.ShouldBe(2);
    }

    [Fact]
    public async Task IsActiveWithoutActiveMembers_WhenItsResultsCameFromAnotherClubsMember()
    {
        // Act
        ClubSummary club = await GetClubAsync(_memberlessSlug);

        // Assert
        (club.IsActive, club.ActiveMemberCount).ShouldBe((true, 0));
    }

    [Fact]
    public async Task HasNoSeasonYears_WhenClubHasNoResults()
    {
        // Act
        ClubSummary club = await GetClubAsync(_emptySlug);

        // Assert
        (club.IsActive, club.ActiveMemberCount, club.TeamCompetitionWinCount).ShouldBe((false, 0, 0));
        club.SeasonYears.ShouldBeEmpty();
    }

    private async Task<ClubSummary> GetClubAsync(string slug)
    {
        List<ClubSummary>? clubs = await _httpClient.GetFromJsonAsync<List<ClubSummary>>(BasePath, CancellationToken.None);

        return clubs.ShouldNotBeNull().Single(c => c.Slug == slug);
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
        string lastName = "History";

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

    private async Task<int> CreateMeetAsync(DateOnly startDate, bool isInTeamCompetition)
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
