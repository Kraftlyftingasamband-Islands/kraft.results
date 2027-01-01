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

        (int meetId, string meetSlug) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 3, 15));

        int participationId = await AddParticipantAsync(meetId, athleteSlug, 80.5m);

        await _authorizedHttpClient.AddBanAsync(athleteSlug, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31));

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
        (int meetId, string meetSlug) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 6, 14));
        int participationId = await AddParticipantAsync(meetId, athleteSlug, 80.5m);
        await _authorizedHttpClient.AddBanAsync(athleteSlug, new DateOnly(2025, 6, 14), new DateOnly(2025, 6, 14));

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

        // A meet held today is one the meet operator still manages.
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        (int meetId, string meetSlug) = await CreateMeetAndGetIdAsync(today);
        int participationId = await AddParticipantAsync(meetId, athleteSlug, 80.5m);
        await _authorizedHttpClient.AddBanAsync(athleteSlug, today, today);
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
        (int meetId, string meetSlug) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 6, 14));
        int participationId = await AddParticipantAsync(meetId, athleteSlug, 80.5m);
        await _authorizedHttpClient.AddBanAsync(athleteSlug, new DateOnly(2024, 1, 1), new DateOnly(2025, 6, 13));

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

        (int meetId, string meetSlug) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 5, 1));

        int bannedParticipationId = await AddParticipantAsync(meetId, bannedSlug, 80.5m);
        int unbannedParticipationId = await AddParticipantAsync(meetId, unbannedSlug, 82.0m);

        await _authorizedHttpClient.AddBanAsync(bannedSlug, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31));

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
        await _recordClient.AddBanAsync(bannedSlug, new DateOnly(2025, 9, 1), new DateOnly(2025, 9, 30));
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

    [Fact]
    public async Task RemovingBan_RestoresStandingsAndRecords()
    {
        // Arrange
        (int meetId, string _) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 9, 20));
        (string leader, int leaderId) = await AddLifterWithTotalAsync(meetId, athleteSlug: null, extra: 10m);
        (string rival, int rivalId) = await AddLifterWithTotalAsync(meetId, athleteSlug: null, extra: 0m);
        Standing leaderBefore = await ReadStandingAsync(leaderId);
        Standing rivalBefore = await ReadStandingAsync(rivalId);
        List<AthleteRecord> recordsBefore = await GetAthleteRecordsAsync(leader);
        recordsBefore.ShouldNotBeEmpty();
        int banId = await _recordClient.AddBanAsync(leader, new DateOnly(2025, 9, 20), new DateOnly(2025, 9, 20));
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        Standing leaderBanned = await ReadStandingAsync(leaderId);
        Standing rivalBanned = await ReadStandingAsync(rivalId);
        List<AthleteRecord> recordsBanned = await GetAthleteRecordsAsync(leader);
        List<AthleteRecord> rivalRecordsBanned = await GetAthleteRecordsAsync(rival);

        // Act
        await ShouldSucceedAsync(_recordClient.DeleteAsync($"/athletes/{leader}/bans/{banId}", CancellationToken.None));

        // Assert
        leaderBanned.ShouldBe(new Standing(true, 0, 0, leaderBefore.Total));
        rivalBanned.ShouldBe(rivalBefore with { Place = 1, TeamPoints = 12 });
        recordsBanned.ShouldBeEmpty();
        rivalRecordsBanned.ShouldNotBeEmpty();
        (await ReadStandingAsync(leaderId)).ShouldBe(leaderBefore);
        (await ReadStandingAsync(rivalId)).ShouldBe(rivalBefore);
        (await GetAthleteRecordsAsync(leader)).ShouldBe(recordsBefore, ignoreOrder: true);
        (await GetAthleteRecordsAsync(rival)).ShouldBeEmpty();
    }

    [Fact]
    public async Task CorrectingBan_RestoresTheMeetItLeaves_AndDisqualifiesAtTheMeetItCovers()
    {
        // Arrange
        (int firstMeetId, string _) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 4, 5));
        (int secondMeetId, string _) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 10, 4));
        (string lifter, int firstId) = await AddLifterWithTotalAsync(firstMeetId, athleteSlug: null, extra: 0m);
        (string _, int secondId) = await AddLifterWithTotalAsync(secondMeetId, lifter, extra: 0m);
        Standing firstBefore = await ReadStandingAsync(firstId);
        Standing secondBefore = await ReadStandingAsync(secondId);
        int banId = await _recordClient.AddBanAsync(lifter, new DateOnly(2025, 4, 1), new DateOnly(2025, 4, 30));
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        (await ReadStandingAsync(firstId)).Disqualified.ShouldBeTrue();

        // Act
        await ShouldSucceedAsync(_recordClient.PutAsJsonAsync(
            $"/athletes/{lifter}/bans/{banId}",
            new CorrectBanCommand(new DateOnly(2025, 10, 1), new DateOnly(2025, 10, 31)),
            CancellationToken.None));

        // Assert
        (await ReadStandingAsync(firstId)).ShouldBe(firstBefore);
        (await ReadStandingAsync(secondId)).ShouldBe(new Standing(true, 0, 0, secondBefore.Total));
    }

    [Fact]
    public async Task RemovingOneOfTwoBans_KeepsTheLifterDisqualified()
    {
        // Arrange
        (int meetId, string _) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 7, 12));
        (string lifter, int participationId) = await AddLifterWithTotalAsync(meetId, athleteSlug: null, extra: 0m);
        int banId = await _recordClient.AddBanAsync(lifter, new DateOnly(2025, 7, 1), new DateOnly(2025, 7, 31));
        await _recordClient.AddBanAsync(lifter, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31));

        // Act
        await ShouldSucceedAsync(_recordClient.DeleteAsync($"/athletes/{lifter}/bans/{banId}", CancellationToken.None));

        // Assert
        (await ReadStandingAsync(participationId)).Disqualified.ShouldBeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangingAStoredBanEndingOnTheLastDate_Recomputes(bool remove)
    {
        // Arrange
        string lifter = await CreateAthleteAsync("BanMax", "m", new DateOnly(1987, 4, 12));
        await InsertStoredBanAsync(lifter, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), new DateTime(9999, 12, 31, 0, 0, 0, DateTimeKind.Unspecified));
        int banId = await GetStoredBanIdAsync(lifter);
        (int meetId, string _) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 8, 9));
        (string _, int participationId) = await AddLifterWithTotalAsync(meetId, lifter, extra: 0m);
        (await ReadStandingAsync(participationId)).Disqualified.ShouldBeTrue();

        // Act
        await ShouldSucceedAsync(remove
            ? _recordClient.DeleteAsync($"/athletes/{lifter}/bans/{banId}", CancellationToken.None)
            : _recordClient.PutAsJsonAsync(
                $"/athletes/{lifter}/bans/{banId}",
                new CorrectBanCommand(new DateOnly(2024, 1, 1), new DateOnly(2024, 12, 31)),
                CancellationToken.None));

        // Assert
        Standing after = await ReadStandingAsync(participationId);
        after.Disqualified.ShouldBeFalse();
        after.Place.ShouldBe(1);
    }

    [Fact]
    public async Task CorrectingAStoredBanToItsOwnPeriod_AppliesIt()
    {
        // Arrange
        (int meetId, string _) = await CreateMeetAndGetIdAsync(new DateOnly(2025, 11, 8));
        (string lifter, int participationId) = await AddLifterWithTotalAsync(meetId, athleteSlug: null, extra: 0m);
        await InsertStoredBanAsync(lifter, new DateTime(2025, 11, 1, 0, 0, 0, DateTimeKind.Unspecified), new DateTime(2025, 11, 30, 0, 0, 0, DateTimeKind.Unspecified));
        int banId = await GetStoredBanIdAsync(lifter);

        // Act
        await ShouldSucceedAsync(_recordClient.PutAsJsonAsync(
            $"/athletes/{lifter}/bans/{banId}",
            new CorrectBanCommand(new DateOnly(2025, 11, 1), new DateOnly(2025, 11, 30)),
            CancellationToken.None));

        // Assert
        (await ReadStandingAsync(participationId)).Disqualified.ShouldBeTrue();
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

    private async Task InsertStoredBanAsync(string athleteSlug, DateTime fromDate, DateTime toDate) =>
        await fixture.ExecuteSqlAsync(
            $"INSERT INTO Bans (AthleteId, FromDate, ToDate) SELECT AthleteId, {fromDate}, {toDate} FROM Athletes WHERE Slug = {athleteSlug}");

    private async Task<int> GetStoredBanIdAsync(string athleteSlug) =>
        (await fixture.SqlQueryAsync<int>(
            $"SELECT b.BanId AS Value FROM Bans b JOIN Athletes a ON a.AthleteId = b.AthleteId WHERE a.Slug = {athleteSlug}")).Single();

    private async Task<Standing> ReadStandingAsync(int participationId) =>
        (await fixture.SqlQueryAsync<Standing>(
            $"SELECT Disqualified, Place, TeamPoints, Total FROM Participations WHERE ParticipationId = {participationId}")).Single();

    private async Task<(string Slug, int ParticipationId)> AddLifterWithTotalAsync(int meetId, string? athleteSlug, decimal extra)
    {
        string slug = athleteSlug ?? await CreateAthleteAsync("BanLift", "m", new DateOnly(1987, 4, 12));
        int participationId = await AddParticipantAsync(meetId, slug, 80.5m);
        await RecordAttemptAsync(_recordClient, meetId, participationId, Discipline.Squat, 1, 140.0m + extra);
        await RecordAttemptAsync(_recordClient, meetId, participationId, Discipline.Bench, 1, 90.0m + extra);
        await RecordAttemptAsync(_recordClient, meetId, participationId, Discipline.Deadlift, 1, 190.0m + extra);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        return (slug, participationId);
    }

    private async Task ShouldSucceedAsync(Task<HttpResponseMessage> request)
    {
        HttpResponseMessage response = await request;
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private sealed record class Standing(bool Disqualified, int Place, int? TeamPoints, decimal Total);
}
