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

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;

[Collection(nameof(AthletesCollection))]
public sealed class GetAthletesOverviewTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/athletes/overview";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly int PreviousYear = Today.Year - 1;

    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<string> _clubSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _authorizedHttpClient = null!;
    private RecordComputationChannel _channel = null!;
    private string _icelandicClubSlug = string.Empty;
    private string _currentYearSlug = string.Empty;
    private string _previousYearSlug = string.Empty;
    private string _lapsedSlug = string.Empty;
    private string _noAttemptsSlug = string.Empty;
    private string _unpublishedSlug = string.Empty;
    private string _upcomingSlug = string.Empty;
    private string _foreignGuestSlug = string.Empty;
    private string _foreignWithoutClubSlug = string.Empty;
    private string _foreignWithIcelandicClubSlug = string.Empty;
    private string _icelandicWithForeignClubSlug = string.Empty;
    private string _onlyDisqualifiedSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_authorizedHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();

        int icelandicClubId;
        (_icelandicClubSlug, icelandicClubId) = await CreateClubAsync("ISL");
        (_, int foreignClubId) = await CreateClubAsync("SWE");

        _currentYearSlug = await CreateAthleteAsync("Zeta", "ISL", icelandicClubId, "f");
        _previousYearSlug = await CreateAthleteAsync("Þór", "ISL", icelandicClubId);
        _lapsedSlug = await CreateAthleteAsync("Lapsed", "ISL", icelandicClubId);
        _noAttemptsSlug = await CreateAthleteAsync("NoAttempts", "ISL", icelandicClubId);
        _unpublishedSlug = await CreateAthleteAsync("Unpublished", "ISL", icelandicClubId);
        _upcomingSlug = await CreateAthleteAsync("Upcoming", "ISL", icelandicClubId);
        _foreignGuestSlug = await CreateAthleteAsync("Guest", "SWE", foreignClubId);
        _foreignWithoutClubSlug = await CreateAthleteAsync("Clubless", "SWE", null);
        _foreignWithIcelandicClubSlug = await CreateAthleteAsync("Örn", "NOR", icelandicClubId);
        _icelandicWithForeignClubSlug = await CreateAthleteAsync("Ari", "ISL", foreignClubId);
        _onlyDisqualifiedSlug = await CreateAthleteAsync("Bombed", "ISL", icelandicClubId);

        int olderMeetId = await CreateMeetAsync(new DateOnly(PreviousYear - 1, 6, 1), publishedResults: true);
        int previousYearMeetId = await CreateMeetAsync(new DateOnly(PreviousYear, 6, 1), publishedResults: true);
        int unpublishedMeetId = await CreateMeetAsync(new DateOnly(PreviousYear, 3, 1), publishedResults: false);
        int currentYearMeetId = await CreateMeetAsync(new DateOnly(Today.Year, 1, 1), publishedResults: true);
        int secondCurrentYearMeetId = await CreateMeetAsync(new DateOnly(Today.Year, 1, 1), publishedResults: true);
        int thirdCurrentYearMeetId = await CreateMeetAsync(new DateOnly(Today.Year, 1, 1), publishedResults: true);
        int upcomingMeetId = await CreateMeetAsync(Today.AddDays(30), publishedResults: true);

        // 93 kg would come first if the disqualified, unattempted or upcoming result counted.
        await AddParticipantWithAttemptAsync(previousYearMeetId, _previousYearSlug, 90.0m, good: true);
        await AddParticipantWithAttemptAsync(currentYearMeetId, _previousYearSlug, 80.5m, good: true);
        await AddParticipantWithAttemptAsync(secondCurrentYearMeetId, _previousYearSlug, 90.0m, good: false);
        _participations.Add((thirdCurrentYearMeetId, await AddParticipantAsync(thirdCurrentYearMeetId, _previousYearSlug, 90.0m)));
        await AddParticipantWithAttemptAsync(upcomingMeetId, _previousYearSlug, 90.0m, good: true);

        // 93 kg would show if results before the previous year or unpublished results counted.
        await AddParticipantWithAttemptAsync(olderMeetId, _icelandicWithForeignClubSlug, 90.0m, good: true);
        await AddParticipantWithAttemptAsync(unpublishedMeetId, _icelandicWithForeignClubSlug, 90.0m, good: true);
        await AddParticipantWithAttemptAsync(previousYearMeetId, _icelandicWithForeignClubSlug, 80.5m, good: true);

        await AddParticipantWithAttemptAsync(currentYearMeetId, _currentYearSlug, 60.0m, good: true);

        await AddParticipantWithAttemptAsync(olderMeetId, _lapsedSlug, 80.5m, good: true);

        _participations.Add((previousYearMeetId, await AddParticipantAsync(previousYearMeetId, _noAttemptsSlug, 80.5m)));

        await AddParticipantWithAttemptAsync(unpublishedMeetId, _unpublishedSlug, 80.5m, good: true);

        await AddParticipantWithAttemptAsync(upcomingMeetId, _upcomingSlug, 80.5m, good: true);

        await AddParticipantWithAttemptAsync(previousYearMeetId, _foreignGuestSlug, 80.5m, good: true);
        await AddParticipantWithAttemptAsync(previousYearMeetId, _foreignWithoutClubSlug, 80.5m, good: true);
        await AddParticipantWithAttemptAsync(previousYearMeetId, _foreignWithIcelandicClubSlug, 80.5m, good: true);

        await AddParticipantWithAttemptAsync(currentYearMeetId, _onlyDisqualifiedSlug, 80.5m, good: false);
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
            await _authorizedHttpClient.DeleteAsync($"/teams/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _httpClient.Dispose();
    }

    [Fact]
    public async Task ReturnsOk_WhenNotAuthenticated()
    {
        // Act
        HttpResponseMessage response = await _httpClient.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ReturnsActiveFromYear_AsPreviousCalendarYear()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.ActiveFromYear.ShouldBe(PreviousYear);
    }

    [Fact]
    public async Task IncludesAthlete_WhenCompetedEarlierInCurrentYear()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.ShouldContain(a => a.Slug == _currentYearSlug);
    }

    [Fact]
    public async Task IncludesAthlete_WhenCompetedInPreviousYear()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.ShouldContain(a => a.Slug == _icelandicWithForeignClubSlug);
    }

    [Fact]
    public async Task ExcludesAthlete_WhenLastCompetedBeforePreviousYear()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.ShouldNotContain(a => a.Slug == _lapsedSlug);
    }

    [Fact]
    public async Task ExcludesAthlete_WhenParticipationHasNoAttempts()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.ShouldNotContain(a => a.Slug == _noAttemptsSlug);
    }

    [Fact]
    public async Task ExcludesAthlete_WhenMeetResultsAreUnpublished()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.ShouldNotContain(a => a.Slug == _unpublishedSlug);
    }

    [Fact]
    public async Task ExcludesAthlete_WhenMeetStartsInFuture()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.ShouldNotContain(a => a.Slug == _upcomingSlug);
    }

    [Fact]
    public async Task ExcludesForeignGuest_WhenClubIsForeign()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.ShouldNotContain(a => a.Slug == _foreignGuestSlug);
    }

    [Fact]
    public async Task ExcludesForeignAthlete_WhenWithoutClub()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.ShouldNotContain(a => a.Slug == _foreignWithoutClubSlug);
    }

    [Fact]
    public async Task IncludesForeignNational_WhenClubIsIcelandic()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.ShouldContain(a => a.Slug == _foreignWithIcelandicClubSlug);
    }

    [Fact]
    public async Task IncludesAthlete_WhenOnlyResultIsDisqualified()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.ShouldContain(a => a.Slug == _onlyDisqualifiedSlug);
    }

    [Fact]
    public async Task ReturnsAthleteFields()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        ActiveAthlete athlete = overview.Athletes.Single(a => a.Slug == _currentYearSlug);
        athlete.Name.ShouldBe($"Zeta{_suffix} Ov");
        athlete.YearOfBirth.ShouldBe(1990);
        athlete.Gender.ShouldBe("f");
        athlete.ClubSlug.ShouldBe(_icelandicClubSlug);
        athlete.Club.ShouldNotBeNullOrWhiteSpace();
        athlete.ParticipationCount.ShouldBe(1);
    }

    [Fact]
    public async Task CountsEveryParticipation_AsGetAthletesDoes()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.Single(a => a.Slug == _previousYearSlug).ParticipationCount.ShouldBe(5);
    }

    [Fact]
    public async Task SortsByNameWithIcelandicAlphabet()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        string[] ours = [_currentYearSlug, _previousYearSlug, _foreignWithIcelandicClubSlug, _icelandicWithForeignClubSlug];
        overview.Athletes
            .Where(a => ours.Contains(a.Slug))
            .Select(a => a.Slug)
            .ShouldBe([_icelandicWithForeignClubSlug, _currentYearSlug, _previousYearSlug, _foreignWithIcelandicClubSlug]);
    }

    [Fact]
    public async Task ReturnsRecentWeightCategories_MostRecentFirst_LeavingOutDisqualifiedUnattemptedAndUpcoming()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.Single(a => a.Slug == _previousYearSlug)
            .RecentWeightCategories.Select(w => w.Title).ShouldBe(["83", "93"]);
    }

    [Fact]
    public async Task ReturnsRecentWeightCategories_LeavingOutResultsBeforePreviousYearAndUnpublished()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.Single(a => a.Slug == _icelandicWithForeignClubSlug)
            .RecentWeightCategories.Select(w => w.Title).ShouldBe(["83"]);
    }

    [Fact]
    public async Task ReturnsNoRecentWeightCategories_WhenEveryRecentResultIsDisqualified()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.Single(a => a.Slug == _onlyDisqualifiedSlug)
            .RecentWeightCategories.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReturnsEachRecentWeightCategoryWithSlugTitleAndMaxWeightAsOrder()
    {
        // Act
        AthletesOverview overview = await GetOverviewAsync();

        // Assert
        overview.Athletes.Single(a => a.Slug == _previousYearSlug)
            .RecentWeightCategories.ShouldBe([
                new ActiveAthleteWeightCategory("83-m", "83", 83.00m),
                new ActiveAthleteWeightCategory("93-m", "93", 93.00m),
            ]);
    }

    private async Task<AthletesOverview> GetOverviewAsync()
    {
        AthletesOverview? overview = await _httpClient.GetFromJsonAsync<AthletesOverview>(Path, CancellationToken.None);

        return overview.ShouldNotBeNull();
    }

    private async Task<(string Slug, int ClubId)> CreateClubAsync(string countryCode)
    {
        CreateClubCommand command = new CreateClubCommandBuilder().WithCountryCode(countryCode).Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/teams", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string location = response.Headers.Location!.ToString();
        int clubId = int.Parse(location.TrimStart('/'), System.Globalization.CultureInfo.InvariantCulture);

        string slug = Slug.Create(command.Title);
        _clubSlugs.Add(slug);
        return (slug, clubId);
    }

    private async Task<string> CreateAthleteAsync(string prefix, string countryCode, int? clubId, string gender = "m")
    {
        string firstName = $"{prefix}{_suffix}";
        string lastName = "Ov";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithGender(gender)
            .WithDateOfBirth(new DateOnly(1990, 1, 1))
            .WithCountryCode(countryCode)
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

    private async Task<int> AddParticipantAsync(int meetId, string athleteSlug, decimal bodyWeight)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(bodyWeight)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);

        return result!.ParticipationId;
    }

    // A good result lifts in every discipline; a bad one only misses a squat, which bombs the lifter out.
    private async Task AddParticipantWithAttemptAsync(int meetId, string athleteSlug, decimal bodyWeight, bool good)
    {
        int participationId = await AddParticipantAsync(meetId, athleteSlug, bodyWeight);
        _participations.Add((meetId, participationId));

        Discipline[] disciplines = good ? [Discipline.Squat, Discipline.Bench, Discipline.Deadlift] : [Discipline.Squat];
        foreach (Discipline discipline in disciplines)
        {
            RecordAttemptCommand command = new RecordAttemptCommandBuilder()
                .WithWeight(100.0m)
                .WithGood(good)
                .Build();

            HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
                $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
                command,
                CancellationToken.None);
            response.EnsureSuccessStatusCode();
        }

        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }
}
