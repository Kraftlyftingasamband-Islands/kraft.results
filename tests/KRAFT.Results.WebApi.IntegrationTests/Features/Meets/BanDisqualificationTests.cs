using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(BanDisqualificationTestsCollection))]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and GUID-derived slugs containing only URL-safe characters")]
[SuppressMessage("Security", "EF1002:Risk of vulnerability to SQL injection", Justification = "SQL is composed from compile-time constants and GUID-derived slugs containing only URL-safe characters")]
public sealed class BanDisqualificationTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private readonly List<string> _banAthleteSlugsToClear = [];
    private IServiceProvider _recordServices = null!;
    private HttpClient _recordClient = null!;
    private RecordComputationChannel _channel = null!;

    public enum NonAdminCaller
    {
        Anonymous,
        MeetOperator,
        UserWithoutRole,
    }

    public ValueTask InitializeAsync()
    {
        WebApplicationFactory<Program> recordFactory = fixture.CreateAuthorizedFactoryWithRecordComputation();
        _recordServices = recordFactory.Services;
        _recordClient = recordFactory.CreateClient();
        _channel = _recordServices.GetRequiredService<RecordComputationChannel>();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (string slug in _banAthleteSlugsToClear)
        {
            await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
            ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
            await dbContext.Database.ExecuteSqlRawAsync(
                $"DELETE FROM Bans WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = '{slug}')",
                CancellationToken.None);
        }

        foreach ((int meetId, int participationId) in _participations)
        {
            await _recordClient.DeleteAsync(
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

        _authorizedHttpClient.Dispose();
        _recordClient.Dispose();
    }

    [Fact]
    public async Task BannedAthlete_IsDisqualified_WithPreservedTotal()
    {
        // Arrange
        string athleteSlug = await CreateAthleteAsync("BanDq", "m", new DateOnly(1990, 6, 15));
        _banAthleteSlugsToClear.Add(athleteSlug);

        (int meetId, string meetSlug) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 3, 15));

        int participationId = await AddParticipantAsync(meetId, athleteSlug, 80.5m);

        await InsertBanCoveringDateAsync(athleteSlug, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31));

        await RecordAttemptAsync(_recordClient, meetId, participationId, Discipline.Squat, 1, 100.0m);
        await RecordAttemptAsync(_recordClient, meetId, participationId, Discipline.Bench, 1, 60.0m);
        await RecordAttemptAsync(_recordClient, meetId, participationId, Discipline.Deadlift, 1, 150.0m);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Act
        IReadOnlyList<MeetParticipation>? participations = await _authorizedHttpClient
            .GetFromJsonAsync<IReadOnlyList<MeetParticipation>>(
                $"/meets/{meetSlug}/participations",
                CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation? banned = participations.FirstOrDefault(p => p.ParticipationId == participationId);
        banned.ShouldNotBeNull();
        banned.Disqualified.ShouldBeTrue();
        banned.Total.ShouldBeGreaterThan(0m);
    }

    [Fact]
    public async Task BannedOnMeetDate_IsTrueInListAndSingleParticipation_WhenBanCoversMeetDate()
    {
        // Arrange
        string athleteSlug = await CreateAthleteAsync("BanFlag", "m", new DateOnly(1991, 2, 3));
        _banAthleteSlugsToClear.Add(athleteSlug);
        (int meetId, string meetSlug) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 6, 14));
        int participationId = await AddParticipantAsync(meetId, athleteSlug, 80.5m);
        await InsertBanCoveringDateAsync(athleteSlug, new DateOnly(2025, 6, 14), new DateOnly(2025, 6, 14));

        // Act
        IReadOnlyList<MeetParticipation>? participations = await _authorizedHttpClient
            .GetFromJsonAsync<IReadOnlyList<MeetParticipation>>($"/meets/{meetSlug}/participations", CancellationToken.None);
        MeetParticipation? single = await _authorizedHttpClient
            .GetFromJsonAsync<MeetParticipation>($"/meets/{meetId}/participations/{participationId}", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        participations.Single(p => p.ParticipationId == participationId).BannedOnMeetDate.ShouldBeTrue();
        single.ShouldNotBeNull();
        single.BannedOnMeetDate.ShouldBeTrue();
    }

    [Theory]
    [InlineData(NonAdminCaller.Anonymous)]
    [InlineData(NonAdminCaller.MeetOperator)]
    [InlineData(NonAdminCaller.UserWithoutRole)]
    public async Task BannedOnMeetDate_IsFalseInList_ForCallerWhoIsNotAdmin(NonAdminCaller caller)
    {
        // Arrange
        string athleteSlug = await CreateAthleteAsync("BanHide", "m", new DateOnly(1991, 2, 3));
        _banAthleteSlugsToClear.Add(athleteSlug);

        // A meet held today is one the meet operator still manages.
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        (int meetId, string meetSlug) = await CreateMeetAndGetIdAsync(today);
        int participationId = await AddParticipantAsync(meetId, athleteSlug, 80.5m);
        await InsertBanCoveringDateAsync(athleteSlug, today, today);
        await RecordAttemptAsync(_recordClient, meetId, participationId, Discipline.Squat, 1, 100.0m);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        using HttpClient client = await CreateClientAsync(caller);

        // Act
        IReadOnlyList<MeetParticipation>? participations = await client
            .GetFromJsonAsync<IReadOnlyList<MeetParticipation>>($"/meets/{meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation banned = participations.Single(p => p.ParticipationId == participationId);
        banned.BannedOnMeetDate.ShouldBeFalse();
        banned.Disqualified.ShouldBeTrue();
    }

    [Fact]
    public async Task BannedOnMeetDate_IsFalseInListAndSingleParticipation_WhenBanEndsBeforeMeetDate()
    {
        // Arrange
        string athleteSlug = await CreateAthleteAsync("BanOld", "m", new DateOnly(1991, 2, 3));
        _banAthleteSlugsToClear.Add(athleteSlug);
        (int meetId, string meetSlug) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 6, 14));
        int participationId = await AddParticipantAsync(meetId, athleteSlug, 80.5m);
        await InsertBanCoveringDateAsync(athleteSlug, new DateOnly(2024, 1, 1), new DateOnly(2025, 6, 13));

        // Act
        IReadOnlyList<MeetParticipation>? participations = await _authorizedHttpClient
            .GetFromJsonAsync<IReadOnlyList<MeetParticipation>>($"/meets/{meetSlug}/participations", CancellationToken.None);
        MeetParticipation? single = await _authorizedHttpClient
            .GetFromJsonAsync<MeetParticipation>($"/meets/{meetId}/participations/{participationId}", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        participations.Single(p => p.ParticipationId == participationId).BannedOnMeetDate.ShouldBeFalse();
        single.ShouldNotBeNull();
        single.BannedOnMeetDate.ShouldBeFalse();
    }

    [Fact]
    public async Task BannedAthlete_IsExcludedFromRankings_WhileUnbannedAthleteIsRanked()
    {
        // Arrange
        string bannedSlug = await CreateAthleteAsync("BanEx1", "m", new DateOnly(1988, 3, 10));
        string unbannedSlug = await CreateAthleteAsync("BanEx2", "m", new DateOnly(1985, 5, 20));
        _banAthleteSlugsToClear.Add(bannedSlug);

        (int meetId, string meetSlug) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 5, 1));

        int bannedParticipationId = await AddParticipantAsync(meetId, bannedSlug, 80.5m);
        int unbannedParticipationId = await AddParticipantAsync(meetId, unbannedSlug, 82.0m);

        await InsertBanCoveringDateAsync(bannedSlug, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31));

        // Banned athlete — valid lifts, but ban covers the meet date
        await RecordAttemptAsync(_recordClient, meetId, bannedParticipationId, Discipline.Squat, 1, 120.0m);
        await RecordAttemptAsync(_recordClient, meetId, bannedParticipationId, Discipline.Bench, 1, 70.0m);
        await RecordAttemptAsync(_recordClient, meetId, bannedParticipationId, Discipline.Deadlift, 1, 160.0m);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Unbanned athlete — valid lifts, should rank 1
        await RecordAttemptAsync(_recordClient, meetId, unbannedParticipationId, Discipline.Squat, 1, 80.0m);
        await RecordAttemptAsync(_recordClient, meetId, unbannedParticipationId, Discipline.Bench, 1, 40.0m);
        await RecordAttemptAsync(_recordClient, meetId, unbannedParticipationId, Discipline.Deadlift, 1, 120.0m);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Act
        IReadOnlyList<MeetParticipation>? participations = await _authorizedHttpClient
            .GetFromJsonAsync<IReadOnlyList<MeetParticipation>>(
                $"/meets/{meetSlug}/participations",
                CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation? banned = participations.FirstOrDefault(p => p.ParticipationId == bannedParticipationId);
        MeetParticipation? unbanned = participations.FirstOrDefault(p => p.ParticipationId == unbannedParticipationId);

        banned.ShouldNotBeNull();
        unbanned.ShouldNotBeNull();
        banned.Rank.ShouldBe(0);
        unbanned.Rank.ShouldBe(1);
    }

    [Fact]
    public async Task AddingBan_DisqualifiesParticipation_ReRanksGroup_AndRebuildsRecords()
    {
        // Arrange
        string bannedSlug = await CreateAthleteAsync("BanAdd1", "m", new DateOnly(1987, 4, 12));
        string rivalSlug = await CreateAthleteAsync("BanAdd2", "m", new DateOnly(1986, 8, 3));
        _banAthleteSlugsToClear.Add(bannedSlug);

        (int meetId, string meetSlug) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 9, 20));

        int bannedParticipationId = await AddParticipantAsync(meetId, bannedSlug, 80.5m);
        int rivalParticipationId = await AddParticipantAsync(meetId, rivalSlug, 82.0m);

        await RecordAttemptAsync(_recordClient, meetId, bannedParticipationId, Discipline.Squat, 1, 150.0m);
        await RecordAttemptAsync(_recordClient, meetId, bannedParticipationId, Discipline.Bench, 1, 100.0m);
        await RecordAttemptAsync(_recordClient, meetId, bannedParticipationId, Discipline.Deadlift, 1, 200.0m);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        await RecordAttemptAsync(_recordClient, meetId, rivalParticipationId, Discipline.Squat, 1, 140.0m);
        await RecordAttemptAsync(_recordClient, meetId, rivalParticipationId, Discipline.Bench, 1, 90.0m);
        await RecordAttemptAsync(_recordClient, meetId, rivalParticipationId, Discipline.Deadlift, 1, 190.0m);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        List<AthleteRecord> bannedRecordsBefore = await GetAthleteRecordsAsync(bannedSlug);
        List<AthleteRecord> rivalRecordsBefore = await GetAthleteRecordsAsync(rivalSlug);
        bannedRecordsBefore.ShouldNotBeEmpty();
        rivalRecordsBefore.ShouldBeEmpty();

        // Act
        await AddBanThroughAthleteAsync(bannedSlug, new DateOnly(2025, 9, 1), new DateOnly(2025, 9, 30));
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);

        // Assert
        IReadOnlyList<MeetParticipation>? participations = await _authorizedHttpClient
            .GetFromJsonAsync<IReadOnlyList<MeetParticipation>>(
                $"/meets/{meetSlug}/participations",
                CancellationToken.None);

        participations.ShouldNotBeNull();
        MeetParticipation banned = participations.Single(p => p.ParticipationId == bannedParticipationId);
        MeetParticipation rival = participations.Single(p => p.ParticipationId == rivalParticipationId);

        banned.Disqualified.ShouldBeTrue();
        banned.Total.ShouldBe(450.0m);
        banned.Rank.ShouldBe(0);
        rival.Rank.ShouldBe(1);

        List<AthleteRecord> bannedRecordsAfter = await GetAthleteRecordsAsync(bannedSlug);
        List<AthleteRecord> rivalRecordsAfter = await GetAthleteRecordsAsync(rivalSlug);
        bannedRecordsAfter.ShouldBeEmpty();
        rivalRecordsAfter.ShouldNotBeEmpty();
    }

    private static async Task RecordAttemptAsync(
        HttpClient client,
        int meetId,
        int participationId,
        Discipline discipline,
        int round,
        decimal weight)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .Build();

        HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/{round}",
            command,
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private async Task<HttpClient> CreateClientAsync(NonAdminCaller caller)
    {
        if (caller == NonAdminCaller.UserWithoutRole)
        {
            return fixture.CreateNonAdminAuthorizedHttpClient();
        }

        HttpClient client = fixture.Factory!.CreateClient();

        if (caller == NonAdminCaller.MeetOperator)
        {
            HttpResponseMessage login = await client.PostAsJsonAsync(
                "/users/login",
                new LoginCommand(TestSeedConstants.MeetOperatorUser.Username, TestSeedConstants.MeetOperatorUser.Password),
                CancellationToken.None);
            login.EnsureSuccessStatusCode();
            AuthenticatedResponse? token = await login.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
        }

        return client;
    }

    private async Task<string> CreateAthleteAsync(string prefix, string gender, DateOnly dateOfBirth)
    {
        string suffix = UniqueShortCode.Next();
        string firstName = $"{prefix}{suffix}";
        string lastName = "Bd";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithGender(gender)
            .WithDateOfBirth(dateOfBirth)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<(int MeetId, string MeetSlug)> CreateMeetAndGetIdAsync(DateOnly startDate)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? meetDetails = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{slug}", CancellationToken.None);

        return (meetDetails!.MeetId, slug);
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

        int participationId = result!.ParticipationId;
        _participations.Add((meetId, participationId));
        return participationId;
    }

    private async Task<List<AthleteRecord>> GetAthleteRecordsAsync(string athleteSlug)
    {
        List<AthleteRecord>? records = await _authorizedHttpClient.GetFromJsonAsync<List<AthleteRecord>>(
            $"/athletes/{athleteSlug}/records",
            CancellationToken.None);

        return records!;
    }

    private async Task AddBanThroughAthleteAsync(string athleteSlug, DateOnly fromDate, DateOnly toDate)
    {
        await using AsyncServiceScope scope = _recordServices.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

        Athlete athlete = await dbContext.Set<Athlete>()
            .Include(a => a.Bans)
            .SingleAsync(a => a.Slug == athleteSlug, CancellationToken.None);

        Ban ban = Ban.Create(
            athlete.AthleteId,
            fromDate.ToDateTime(TimeOnly.MinValue),
            toDate.ToDateTime(TimeOnly.MinValue)).FromResult();

        athlete.AddBan(ban);

        await dbContext.SaveChangesAsync(CancellationToken.None);
    }

    private async Task InsertBanCoveringDateAsync(string athleteSlug, DateOnly fromDate, DateOnly toDate)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

        await dbContext.Database.ExecuteSqlRawAsync(
            $"""
            DECLARE @aid INT = (SELECT AthleteId FROM Athletes WHERE Slug = '{athleteSlug}');
            INSERT INTO Bans (AthleteId, FromDate, ToDate) VALUES (@aid, '{fromDate:yyyy-MM-dd}', '{toDate:yyyy-MM-dd}');
            """,
            CancellationToken.None);
    }
}
