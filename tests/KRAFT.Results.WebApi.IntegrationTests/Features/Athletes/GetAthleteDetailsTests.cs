using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;

[Collection(nameof(AthletesCollection))]
public sealed class GetAthleteDetailsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/athletes";

    private readonly HttpClient _authorizedClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private string _slug = string.Empty;
    private HttpClient? _seedClient;
    private RecordComputationChannel? _channel;

    public async ValueTask InitializeAsync()
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder().Build();
        await _authorizedClient.PostAsJsonAsync(BasePath, command, CancellationToken.None);

        List<AthleteSummary>? athletes = await _authorizedClient.GetFromJsonAsync<List<AthleteSummary>>(BasePath, CancellationToken.None);
        AthleteSummary athlete = athletes!.First(a => a.Name == $"{command.FirstName} {command.LastName}");
        _slug = athlete.Slug!;
    }

    public async ValueTask DisposeAsync()
    {
        if (_seedClient is not null)
        {
            foreach ((int meetId, int participationId) in _participations)
            {
                await _seedClient.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
            }

            await _channel!.WaitUntilDrainedAsync(CancellationToken.None);

            foreach (string meetSlug in _meetSlugs)
            {
                await _seedClient.DeleteAsync($"/meets/{meetSlug}", CancellationToken.None);
            }

            _seedClient.Dispose();
        }

        foreach (string athleteSlug in _athleteSlugs)
        {
            await _authorizedClient.DeleteAsync($"/athletes/{athleteSlug}", CancellationToken.None);
        }

        if (!string.IsNullOrEmpty(_slug))
        {
            try
            {
                await _authorizedClient.DeleteAsync($"/athletes/{_slug}", CancellationToken.None);
            }
            catch (HttpRequestException)
            {
                // Best-effort cleanup; do not mask test failures.
            }
        }

        _authorizedClient.Dispose();
        _unauthorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task ReturnsOk_WhenAthleteExists()
    {
        // Arrange
        string path = $"{BasePath}/{_slug}";

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.GetAsync(path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deserializes()
    {
        // Arrange
        string path = $"{BasePath}/{_slug}";

        // Act
        AthleteDetails? response = await _unauthorizedHttpClient.GetFromJsonAsync<AthleteDetails>(path, CancellationToken.None);

        // Assert
        response.ShouldNotBeNull();
    }

    [Fact]
    public async Task ReturnsCorrectAthlete()
    {
        // Arrange
        string path = $"{BasePath}/{_slug}";

        // Act
        AthleteDetails? response = await _unauthorizedHttpClient.GetFromJsonAsync<AthleteDetails>(path, CancellationToken.None);

        // Assert
        response!.Slug.ShouldBe(_slug);
    }

    [Fact]
    public async Task ReturnsNotFound_WhenAthleteDoesNotExist()
    {
        // Arrange
        string path = $"{BasePath}/{Guid.NewGuid()}";

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.GetAsync(path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task WhenTeamHasLogo_ProjectsClubShortTitleAndClubLogoImageFilename()
    {
        // Arrange — seed a logo filename onto the seeded team via SQL (no write endpoint for LogoImageFilename).
        // Uses TestSeedConstants.Athlete.Slug because that athlete is pre-assigned to TestSeedConstants.Club
        // in the database seed, which is the team whose logo we mutate here.
        const string LogoFilename = "team-logo.png";

        await fixture.ExecuteSqlAsync(
            $"UPDATE Teams SET LogoImageFilename = {LogoFilename} WHERE TeamId = {TestSeedConstants.Club.Id}");

        try
        {
            string path = $"{BasePath}/{TestSeedConstants.Athlete.Slug}";

            // Act
            AthleteDetails? response = await _unauthorizedHttpClient.GetFromJsonAsync<AthleteDetails>(path, CancellationToken.None);

            // Assert
            response.ShouldNotBeNull();
            response.ShouldSatisfyAllConditions(
                () => response.Club.ShouldBe(TestSeedConstants.Club.TitleFull),
                () => response.ClubShortTitle.ShouldBe(TestSeedConstants.Club.TitleShort),
                () => response.ClubLogoImageFilename.ShouldBe(LogoFilename),
                () => response.ClubSlug.ShouldBe(TestSeedConstants.Club.Slug));
        }
        finally
        {
            // Restore to NULL so this test's mutation does not bleed into other tests.
            await fixture.ExecuteSqlAsync(
                $"UPDATE Teams SET LogoImageFilename = NULL WHERE TeamId = {TestSeedConstants.Club.Id}");
        }
    }

    [Fact]
    public async Task WhenTeamHasNoLogo_ClubLogoImageFilenameIsNull()
    {
        // Arrange — the seeded team has no logo by default (LogoImageFilename is NULL in seed).
        // Uses TestSeedConstants.Athlete.Slug because that athlete is pre-assigned to TestSeedConstants.Club.
        string path = $"{BasePath}/{TestSeedConstants.Athlete.Slug}";

        // Act
        AthleteDetails? response = await _unauthorizedHttpClient.GetFromJsonAsync<AthleteDetails>(path, CancellationToken.None);

        // Assert
        response.ShouldNotBeNull();
        response.ShouldSatisfyAllConditions(
            () => response.ClubShortTitle.ShouldBe(TestSeedConstants.Club.TitleShort),
            () => response.ClubLogoImageFilename.ShouldBeNull());
    }

    [Fact]
    public async Task WhenAthleteIsOpenAge_AgeCategoryIsOpenLabel()
    {
        // Arrange — age is derived from the birth year only, so seeding relative to the current year keeps it stable.
        DateOnly dateOfBirth = new(DateTime.UtcNow.Year - 30, 6, 15);
        string slug = await CreateAthleteAsync("m", dateOfBirth);

        // Act
        AthleteDetails? response = await _unauthorizedHttpClient.GetFromJsonAsync<AthleteDetails>(
            $"{BasePath}/{slug}", TestContext.Current.CancellationToken);

        // Assert
        response!.AgeCategory.ShouldBe("Opinn flokkur");
    }

    [Fact]
    public async Task WhenAthleteIsJuniorAge_AgeCategoryIsJuniorLabel()
    {
        // Arrange
        DateOnly dateOfBirth = new(DateTime.UtcNow.Year - 20, 6, 15);
        string slug = await CreateAthleteAsync("f", dateOfBirth);

        // Act
        AthleteDetails? response = await _unauthorizedHttpClient.GetFromJsonAsync<AthleteDetails>(
            $"{BasePath}/{slug}", TestContext.Current.CancellationToken);

        // Assert
        response!.AgeCategory.ShouldBe("Unglingaflokkur");
    }

    [Fact]
    public async Task WhenAthleteHasNoDateOfBirth_AgeCategoryIsNull()
    {
        // Arrange — legacy athletes may lack a date of birth, but no endpoint can clear it, so SQL sets it.
        string slug = await CreateAthleteAsync("m", new DateOnly(DateTime.UtcNow.Year - 30, 6, 15));
        await fixture.ExecuteSqlAsync($"UPDATE Athletes SET DateOfBirth = NULL WHERE Slug = {slug}");

        // Act
        AthleteDetails? response = await _unauthorizedHttpClient.GetFromJsonAsync<AthleteDetails>(
            $"{BasePath}/{slug}", TestContext.Current.CancellationToken);

        // Assert
        response!.AgeCategory.ShouldBeNull();
    }

    [Fact]
    public async Task WhenAthleteHasParticipations_LatestWeightCategoryIsFromLatestNonDisqualifiedMeet()
    {
        // Arrange
        string slug = await CreateAthleteAsync("m", new DateOnly(DateTime.UtcNow.Year - 30, 6, 15));

        int earlierMeetId = await CreateMeetAndGetIdAsync(new DateOnly(2024, 1, 10));
        int earlierParticipationId = await AddParticipantAsync(earlierMeetId, slug, 80.5m);
        await RecordFullTotalAsync(earlierMeetId, earlierParticipationId);

        int laterMeetId = await CreateMeetAndGetIdAsync(new DateOnly(2024, 6, 1));
        int laterParticipationId = await AddParticipantAsync(laterMeetId, slug, 90.0m);
        await RecordFullTotalAsync(laterMeetId, laterParticipationId);

        int disqualifiedMeetId = await CreateMeetAndGetIdAsync(new DateOnly(2024, 9, 1));
        int disqualifiedParticipationId = await AddParticipantAsync(disqualifiedMeetId, slug, 80.5m);
        await RecordAttemptAsync(disqualifiedMeetId, disqualifiedParticipationId, Discipline.Squat, 100.0m, good: false);
        await _channel!.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Act
        AthleteDetails? response = await _unauthorizedHttpClient.GetFromJsonAsync<AthleteDetails>(
            $"{BasePath}/{slug}", TestContext.Current.CancellationToken);

        // Assert
        response!.LatestWeightCategory.ShouldBe("93");
    }

    [Fact]
    public async Task WhenAthleteHasNoParticipations_LatestWeightCategoryIsNull()
    {
        // Arrange
        string path = $"{BasePath}/{_slug}";

        // Act
        AthleteDetails? response = await _unauthorizedHttpClient.GetFromJsonAsync<AthleteDetails>(path, TestContext.Current.CancellationToken);

        // Assert
        response!.LatestWeightCategory.ShouldBeNull();
    }

    private async Task<string> CreateAthleteAsync(string gender, DateOnly dateOfBirth)
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithGender(gender)
            .WithDateOfBirth(dateOfBirth)
            .Build();

        HttpResponseMessage response = await _authorizedClient.PostAsJsonAsync(
            BasePath, command, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{command.FirstName} {command.LastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> CreateMeetAndGetIdAsync(DateOnly startDate)
    {
        if (_seedClient is null)
        {
            (_seedClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();
        }

        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .Build();

        HttpResponseMessage response = await _seedClient.PostAsJsonAsync(
            "/meets", command, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        string meetSlug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(meetSlug);

        MeetDetails? meetDetails = await _seedClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{meetSlug}", TestContext.Current.CancellationToken);

        return meetDetails!.MeetId;
    }

    private async Task<int> AddParticipantAsync(int meetId, string athleteSlug, decimal bodyWeight)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(bodyWeight)
            .Build();

        HttpResponseMessage response = await _seedClient!.PostAsJsonAsync(
            $"/meets/{meetId}/participants", command, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(TestContext.Current.CancellationToken);

        _participations.Add((meetId, result!.ParticipationId));
        return result.ParticipationId;
    }

    private async Task RecordFullTotalAsync(int meetId, int participationId)
    {
        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, 100.0m, good: true);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, 70.0m, good: true);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, 120.0m, good: true);
        await _channel!.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task RecordAttemptAsync(int meetId, int participationId, Discipline discipline, decimal weight, bool good)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .WithGood(good)
            .Build();

        HttpResponseMessage response = await _seedClient!.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
    }
}
