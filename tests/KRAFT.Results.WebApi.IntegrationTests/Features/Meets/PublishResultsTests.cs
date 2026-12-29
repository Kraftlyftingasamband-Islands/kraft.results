using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

// Records are shared by every meet in the database, so these tests run in the collection that recomputes them.
[Collection(nameof(MeetResultInputsChangeTestsCollection))]
public sealed class PublishResultsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string CurrentEra = "current-era";

    private static readonly DateOnly MeetDate = new(2025, 3, 15);
    private static readonly DateOnly LaterMeetDate = new(2025, 4, 12);
    private static readonly DateOnly OpenDateOfBirth = new(1995, 1, 1);
    private static readonly DateTime EarlierStamp = new(2020, 1, 2, 0, 0, 0, DateTimeKind.Unspecified);

    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private readonly HttpClient _anonymous = fixture.Factory!.CreateClient();
    private readonly HttpClient _operator = fixture.Factory!.CreateClient();
    private HttpClient _admin = null!;
    private RecordComputationChannel _channel = null!;

    public async ValueTask InitializeAsync()
    {
        (_admin, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();

        HttpResponseMessage login = await _operator.PostAsJsonAsync(
            "/users/login",
            new LoginCommand(TestSeedConstants.MeetOperatorUser.Username, TestSeedConstants.MeetOperatorUser.Password),
            CancellationToken.None);
        login.EnsureSuccessStatusCode();
        AuthenticatedResponse? token = await login.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
        _operator.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (string slug in _athleteSlugs)
        {
            await fixture.ExecuteSqlAsync(
                $"DELETE FROM Bans WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {slug})");
        }

        foreach ((int meetId, int participationId) in _participations)
        {
            await _admin.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        await _channel.WaitUntilDrainedAsync(CancellationToken.None);

        foreach (string slug in _meetSlugs)
        {
            await _admin.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _admin.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        _admin.Dispose();
        _anonymous.Dispose();
        _operator.Dispose();
    }

    [Fact]
    public async Task ShowsResultsToVisitors_AfterPublishing()
    {
        // Arrange
        (int meetId, string meetSlug) = await CreateMeetAsync(MeetDate, published: false);
        await SeedLifterAsync(meetId);

        List<MeetParticipation> before = await GetParticipationsAsync(_anonymous, meetSlug);
        before.ShouldBeEmpty();

        // Act
        HttpResponseMessage response = await PublishAsync(_admin, meetSlug);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        List<MeetParticipation> after = await GetParticipationsAsync(_anonymous, meetSlug);
        after.Count.ShouldBe(1);
        after[0].Total.ShouldBe(580.0m);
    }

    [Fact]
    public async Task SetsLiftAndTotalRecords_WhenResultsArePublished()
    {
        // Arrange
        (int earlierMeetId, string _) = await CreateMeetAsync(MeetDate, published: true);
        string previousHolderSlug = await SeedLifterAsync(earlierMeetId);
        List<string> previousCategories = await HeldOpenRecordCategoriesAsync(previousHolderSlug);
        previousCategories.ShouldContain(RecordCategory.Squat.ToDisplayName());
        previousCategories.ShouldContain(RecordCategory.Total.ToDisplayName());

        (int meetId, string meetSlug) = await CreateMeetAsync(LaterMeetDate, published: false);
        string lifterSlug = await SeedLifterAsync(meetId, extra: 10.0m);
        (await HeldOpenRecordCategoriesAsync(lifterSlug)).ShouldBeEmpty();

        // Act
        await PublishAsync(_admin, meetSlug);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        (await HeldOpenRecordCategoriesAsync(lifterSlug)).ShouldBe(previousCategories, ignoreOrder: true);
        (await HeldOpenRecordCategoriesAsync(previousHolderSlug)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ChangesNoOtherSetting_WhenPublishing()
    {
        // Arrange
        (int _, string meetSlug) = await CreateMeetAsync(MeetDate, published: false);
        MeetDetails before = await GetMeetAsync(meetSlug);

        // Act
        await PublishAsync(_admin, meetSlug);

        // Assert
        MeetDetails after = await GetMeetAsync(meetSlug);
        after.PublishedResults.ShouldBeTrue();
        after.Disciplines.ShouldBe(before.Disciplines);
        (after with { PublishedResults = before.PublishedResults, Disciplines = before.Disciplines }).ShouldBe(before);
    }

    [Fact]
    public async Task StampsModifiedOnAndModifiedBy_WhenPublishing()
    {
        // Arrange
        (int meetId, string meetSlug) = await CreateMeetAsync(MeetDate, published: false);
        await fixture.ExecuteSqlAsync(
            $"UPDATE Meets SET ModifiedOn = {EarlierStamp}, ModifiedBy = {"seed"} WHERE MeetId = {meetId}");

        // Act
        await PublishAsync(_admin, meetSlug);

        // Assert
        MeetAudit audit = await ReadAuditAsync(meetId);
        audit.ModifiedBy.ShouldBe(Constants.TestUser.Username);
        audit.ModifiedOn.ShouldBeGreaterThan(EarlierStamp);
    }

    [Fact]
    public async Task LeavesMeetUnchanged_WhenResultsAreAlreadyPublished()
    {
        // Arrange
        (int meetId, string meetSlug) = await CreateMeetAsync(MeetDate, published: false);
        string athleteSlug = await SeedLifterAsync(meetId);
        await PublishAsync(_admin, meetSlug);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        await fixture.ExecuteSqlAsync(
            $"UPDATE Meets SET ModifiedOn = {EarlierStamp}, ModifiedBy = {"seed"} WHERE MeetId = {meetId}");

        // A ban inserted without its domain event leaves stored results stale, so a recompute would disqualify the lifter.
        await InsertBanWithoutEventAsync(athleteSlug, MeetDate);

        // Act
        HttpResponseMessage response = await PublishAsync(_admin, meetSlug);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        MeetAudit audit = await ReadAuditAsync(meetId);
        audit.ModifiedOn.ShouldBe(EarlierStamp);
        audit.ModifiedBy.ShouldBe("seed");
        MeetParticipation participation = (await GetParticipationsAsync(_admin, meetSlug)).Single();
        participation.Disqualified.ShouldBeFalse();
        participation.Rank.ShouldBe(1);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WithoutASignIn()
    {
        // Arrange
        (int _, string meetSlug) = await CreateMeetAsync(MeetDate, published: false);

        // Act
        HttpResponseMessage response = await PublishAsync(_anonymous, meetSlug);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await GetMeetAsync(meetSlug)).PublishedResults.ShouldBeFalse();
    }

    [Fact]
    public async Task ReturnsForbidden_ToAMeetOperator()
    {
        // Arrange
        (int _, string meetSlug) = await CreateMeetAsync(MeetDate, published: false);

        // Act
        HttpResponseMessage response = await PublishAsync(_operator, meetSlug);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetMeetAsync(meetSlug)).PublishedResults.ShouldBeFalse();
    }

    [Fact]
    public async Task ReturnsNotFound_WhenMeetDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await PublishAsync(_admin, $"no-such-meet-{Guid.NewGuid():N}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.NotFound");
    }

    private static Task<HttpResponseMessage> PublishAsync(HttpClient client, string meetSlug) =>
        client.PostAsync($"/meets/{meetSlug}/results/publish", content: null, CancellationToken.None);

    private static async Task<List<MeetParticipation>> GetParticipationsAsync(HttpClient client, string meetSlug)
    {
        List<MeetParticipation>? participations = await client.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{meetSlug}/participations",
            CancellationToken.None);

        participations.ShouldNotBeNull();
        return participations;
    }

    private async Task<MeetAudit> ReadAuditAsync(int meetId) =>
        (await fixture.SqlQueryAsync<MeetAudit>(
            $"SELECT ModifiedOn, ModifiedBy FROM Meets WHERE MeetId = {meetId}")).Single();

    private async Task<MeetDetails> GetMeetAsync(string meetSlug)
    {
        MeetDetails? details = await _admin.GetFromJsonAsync<MeetDetails>($"/meets/{meetSlug}", CancellationToken.None);
        details.ShouldNotBeNull();
        return details;
    }

    private async Task<string> SeedLifterAsync(int meetId, decimal extra = 0.0m)
    {
        string athleteSlug = await CreateAthleteAsync();
        int participationId = await AddParticipantAsync(meetId, athleteSlug);

        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, 200.0m + extra);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, 130.0m + extra);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, 250.0m + extra);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        return athleteSlug;
    }

    private async Task<List<string>> HeldOpenRecordCategoriesAsync(string athleteSlug)
    {
        List<RecordGroup>? groups = await _admin.GetFromJsonAsync<List<RecordGroup>>(
            $"/records?gender=m&ageCategory=open&equipmentType=classic&era={CurrentEra}",
            CancellationToken.None);

        groups.ShouldNotBeNull();
        return groups
            .Where(g => g.Records.Any(r => r.AthleteSlug == athleteSlug))
            .Select(g => g.Category)
            .ToList();
    }

    private async Task<(int MeetId, string MeetSlug)> CreateMeetAsync(DateOnly startDate, bool published)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithTitle($"Birta úrslit {Guid.NewGuid():N}")
            .WithStartDate(startDate)
            .WithIsRaw(true)
            .WithRecordsPossible(true)
            .WithPublishedResults(published)
            .WithText("Mótstexti")
            .WithLocation("Selfoss")
            .Build();

        HttpResponseMessage response = await _admin.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        return ((await GetMeetAsync(slug)).MeetId, slug);
    }

    private async Task<string> CreateAthleteAsync()
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithGender("m")
            .WithDateOfBirth(OpenDateOfBirth)
            .WithCountryCode("ISL")
            .Build();

        HttpResponseMessage response = await _admin.PostAsJsonAsync("/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{command.FirstName} {command.LastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> AddParticipantAsync(int meetId, string athleteSlug)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(80.5m)
            .WithAgeCategorySlug("open")
            .Build();

        HttpResponseMessage response = await _admin.PostAsJsonAsync(
            $"/meets/{meetId}/participants",
            command,
            CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = result!.ParticipationId;
        _participations.Add((meetId, participationId));
        return participationId;
    }

    private async Task RecordAttemptAsync(int meetId, int participationId, Discipline discipline, decimal weight)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .WithGood(true)
            .Build();

        HttpResponseMessage response = await _admin.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private Task InsertBanWithoutEventAsync(string athleteSlug, DateOnly meetDate)
    {
        DateTime from = meetDate.AddDays(-1).ToDateTime(TimeOnly.MinValue);
        DateTime to = meetDate.AddDays(1).ToDateTime(TimeOnly.MinValue);

        return fixture.ExecuteSqlAsync(
            $"INSERT INTO Bans (AthleteId, FromDate, ToDate) SELECT AthleteId, {from}, {to} FROM Athletes WHERE Slug = {athleteSlug}");
    }

    private sealed record class MeetAudit(DateTime ModifiedOn, string ModifiedBy);
}
