using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs;

[Collection(nameof(ClubsCollection))]
public sealed class GetClubDetailsMemberActivityTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/teams";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly int PreviousYear = Today.Year - 1;

    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _authorizedHttpClient = null!;
    private RecordComputationChannel _channel = null!;
    private string _clubSlug = string.Empty;
    private string _currentYearSlug = string.Empty;
    private string _recentSlug = string.Empty;
    private string _lapsedSlug = string.Empty;
    private string _noAttemptsSlug = string.Empty;
    private string _unpublishedSlug = string.Empty;
    private string _upcomingSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_authorizedHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();

        int clubId;
        (_clubSlug, clubId) = await CreateClubAsync();

        _currentYearSlug = await CreateAthleteAsync("CurrentYear", clubId);
        _recentSlug = await CreateAthleteAsync("Recent", clubId);
        _lapsedSlug = await CreateAthleteAsync("Lapsed", clubId);
        _noAttemptsSlug = await CreateAthleteAsync("NoAttempts", clubId);
        _unpublishedSlug = await CreateAthleteAsync("Unpublished", clubId);
        _upcomingSlug = await CreateAthleteAsync("Upcoming", clubId);

        int olderMeetId = await CreateMeetAsync(new DateOnly(PreviousYear - 2, 6, 1), publishedResults: true);
        int lapsedMeetId = await CreateMeetAsync(new DateOnly(PreviousYear - 1, 6, 1), publishedResults: true);
        int previousYearMeetId = await CreateMeetAsync(new DateOnly(PreviousYear, 6, 1), publishedResults: true);
        int unpublishedMeetId = await CreateMeetAsync(new DateOnly(PreviousYear, 3, 1), publishedResults: false);
        int currentYearMeetId = await CreateMeetAsync(new DateOnly(Today.Year, 1, 1), publishedResults: true);
        int upcomingMeetId = await CreateMeetAsync(Today.AddDays(30), publishedResults: true);

        // Results recorded for another club still count as the member having competed.
        await AddParticipantWithAttemptAsync(olderMeetId, _recentSlug, TestSeedConstants.Club.Id);
        await AddParticipantWithAttemptAsync(previousYearMeetId, _recentSlug, TestSeedConstants.Club.Id);

        await AddParticipantWithAttemptAsync(previousYearMeetId, _currentYearSlug, clubId);
        await AddParticipantWithAttemptAsync(currentYearMeetId, _currentYearSlug, clubId);

        await AddParticipantWithAttemptAsync(lapsedMeetId, _lapsedSlug, clubId);

        _participations.Add((previousYearMeetId, await AddParticipantAsync(previousYearMeetId, _noAttemptsSlug, clubId)));

        await AddParticipantWithAttemptAsync(unpublishedMeetId, _unpublishedSlug, clubId);

        await AddParticipantWithAttemptAsync(upcomingMeetId, _upcomingSlug, clubId);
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

        await _authorizedHttpClient.DeleteAsync($"{BasePath}/{_clubSlug}", CancellationToken.None);

        _authorizedHttpClient.Dispose();
        _httpClient.Dispose();
    }

    [Fact]
    public async Task ReturnsActiveFromYear_AsPreviousCalendarYear()
    {
        // Act
        ClubDetails details = await GetDetailsAsync();

        // Assert
        details.ActiveFromYear.ShouldBe(PreviousYear);
    }

    [Fact]
    public async Task ReturnsLatestYearCompetedForAnyClub_AndActive_WhenMemberCompetedInPreviousYear()
    {
        // Act
        ClubDetails details = await GetDetailsAsync();

        // Assert
        ClubMember member = details.Members.Single(m => m.Slug == _recentSlug);
        member.LastCompetedYear.ShouldBe(PreviousYear);
        member.IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task ReturnsCurrentYear_AndActive_WhenMemberCompetedEarlierInCurrentYear()
    {
        // Act
        ClubDetails details = await GetDetailsAsync();

        // Assert
        ClubMember member = details.Members.Single(m => m.Slug == _currentYearSlug);
        member.LastCompetedYear.ShouldBe(Today.Year);
        member.IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task ReturnsInactive_WhenMemberLastCompetedBeforePreviousYear()
    {
        // Act
        ClubDetails details = await GetDetailsAsync();

        // Assert
        ClubMember member = details.Members.Single(m => m.Slug == _lapsedSlug);
        member.LastCompetedYear.ShouldBe(PreviousYear - 1);
        member.IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task ReturnsNeverCompeted_WhenParticipationHasNoAttempts()
    {
        // Act
        ClubDetails details = await GetDetailsAsync();

        // Assert
        ClubMember member = details.Members.Single(m => m.Slug == _noAttemptsSlug);
        member.LastCompetedYear.ShouldBeNull();
        member.IsActive.ShouldBeFalse();
        member.ParticipationCount.ShouldBe(1);
    }

    [Fact]
    public async Task ReturnsNeverCompeted_WhenMeetResultsAreUnpublished()
    {
        // Act
        ClubDetails details = await GetDetailsAsync();

        // Assert
        ClubMember member = details.Members.Single(m => m.Slug == _unpublishedSlug);
        member.LastCompetedYear.ShouldBeNull();
        member.IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task ReturnsNeverCompeted_WhenMeetStartsInFuture()
    {
        // Act
        ClubDetails details = await GetDetailsAsync();

        // Assert
        ClubMember member = details.Members.Single(m => m.Slug == _upcomingSlug);
        member.LastCompetedYear.ShouldBeNull();
        member.IsActive.ShouldBeFalse();
    }

    private async Task<ClubDetails> GetDetailsAsync()
    {
        ClubDetails? details = await _httpClient.GetFromJsonAsync<ClubDetails>(
            $"{BasePath}/{_clubSlug}", CancellationToken.None);

        return details.ShouldNotBeNull();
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

        return (club.Slug, clubId);
    }

    private async Task<string> CreateAthleteAsync(string prefix, int clubId)
    {
        string firstName = $"{prefix}{_suffix}";
        string lastName = "Ca";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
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

    private async Task<int> CreateMeetAsync(DateOnly startDate, bool publishedResults)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithPublishedResults(publishedResults)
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

    private async Task<int> AddParticipantAsync(int meetId, string athleteSlug, int clubId)
    {
        await ClubHistorySeeding.GiveClubAtMeetAsync(fixture, _authorizedHttpClient, athleteSlug, clubId, meetId);

        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);

        return result!.ParticipationId;
    }

    private async Task AddParticipantWithAttemptAsync(int meetId, string athleteSlug, int clubId)
    {
        int participationId = await AddParticipantAsync(meetId, athleteSlug, clubId);
        _participations.Add((meetId, participationId));

        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(100.0m)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)Discipline.Squat}/1",
            command,
            CancellationToken.None);
        response.EnsureSuccessStatusCode();

        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }
}
