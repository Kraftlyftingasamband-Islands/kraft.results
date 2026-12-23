using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs;

[Collection(nameof(GetClubRecordsTestsCollection))]
public sealed class GetClubRecordsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string BasePath = "/teams";
    private const string TestCreatedBy = "club-records-test";
    private const decimal StandardWithLifterWeight = 222.5m;
    private const decimal StandardWithoutLifterWeight = 240.0m;
    private const decimal TotalWilksWeight = 345.67m;
    private const decimal TotalIpfPointsWeight = 456.78m;

    private static readonly int MeetYear = DateTime.UtcNow.Year - 2;

    private readonly HttpClient _httpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<string> _clubSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _authorizedHttpClient = null!;
    private RecordComputationChannel _channel = null!;

    private string _clubSlug = string.Empty;
    private string _otherClubSlug = string.Empty;
    private string _emptyClubSlug = string.Empty;
    private string _transferredSlug = string.Empty;
    private string _supersededSlug = string.Empty;
    private string _otherClubLifterSlug = string.Empty;
    private string _tieClubSlug = string.Empty;
    private string _tieFirstByNameSlug = string.Empty;
    private string _tieSecondByNameSlug = string.Empty;
    private int _transferredParticipationId;

    public async ValueTask InitializeAsync()
    {
        (_authorizedHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();

        int clubId;
        int otherClubId;
        (_clubSlug, clubId) = await CreateClubAsync();
        (_otherClubSlug, otherClubId) = await CreateClubAsync();
        (_emptyClubSlug, _) = await CreateClubAsync();

        int firstMeetId = await CreateMeetAsync(new DateOnly(MeetYear, 3, 15));
        int laterMeetId = await CreateMeetAsync(new DateOnly(MeetYear, 9, 15));
        int equippedMeetId = await CreateMeetAsync(new DateOnly(MeetYear, 6, 15), isRaw: false);

        // Now a member of the other club, but competed for the club at the meet.
        _transferredSlug = await CreateAthleteAsync("Ari", otherClubId);
        _transferredParticipationId = await AddParticipantAsync(firstMeetId, _transferredSlug, clubId, 80.5m);
        await RecordFullTotalAsync(firstMeetId, _transferredParticipationId, 200m, 130m, 250m);
        int equippedParticipationId = await AddParticipantAsync(equippedMeetId, _transferredSlug, clubId, 80.5m);
        await RecordFullTotalAsync(equippedMeetId, equippedParticipationId, 210m, 140m, 260m);

        _supersededSlug = await CreateAthleteAsync("Bragi", clubId);
        int supersededParticipationId = await AddParticipantAsync(firstMeetId, _supersededSlug, clubId, 92m);
        await RecordFullTotalAsync(firstMeetId, supersededParticipationId, 180m, 100m, 200m);

        // A heavier squat in the same slot, for the other club, takes the squat record.
        _otherClubLifterSlug = await CreateAthleteAsync("Dagur", otherClubId);
        int otherParticipationId = await AddParticipantAsync(laterMeetId, _otherClubLifterSlug, otherClubId, 92m);
        await RecordFullTotalAsync(laterMeetId, otherParticipationId, 190m, 90m, 190m);

        // Two holders with equal record counts, in equipped slots no other lifter here holds.
        int tieClubId;
        (_tieClubSlug, tieClubId) = await CreateClubAsync();
        _tieSecondByNameSlug = await CreateAthleteAsync("Zeta", tieClubId);
        int zetaParticipationId = await AddParticipantAsync(equippedMeetId, _tieSecondByNameSlug, tieClubId, 90m);
        await RecordFullTotalAsync(equippedMeetId, zetaParticipationId, 250m, 160m, 280m);
        _tieFirstByNameSlug = await CreateAthleteAsync("Alfa", tieClubId, gender: "f");
        int alfaParticipationId = await AddParticipantAsync(equippedMeetId, _tieFirstByNameSlug, tieClubId, 60m);
        await RecordFullTotalAsync(equippedMeetId, alfaParticipationId, 150m, 90m, 180m);

        await SeedStandardsAsync(_transferredParticipationId);
        await SeedPointsRecordsAsync(supersededParticipationId);
    }

    public async ValueTask DisposeAsync()
    {
        await fixture.ExecuteSqlAsync($"DELETE FROM Records WHERE CreatedBy = {TestCreatedBy}");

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
    public async Task ReturnsNotFound_WhenClubDoesNotExist()
    {
        // Act
        HttpResponseMessage response = await _httpClient.GetAsync(
            $"{BasePath}/no-club-{_suffix}/records", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ReturnsNoHolders_WhenClubHoldsNoRecords()
    {
        // Act
        ClubRecords records = await GetRecordsAsync(_emptyClubSlug);

        // Assert
        records.Holders.ShouldBeEmpty();
    }

    [Fact]
    public async Task AttributesRecordsToClubAtMeet_NotToCurrentClub()
    {
        // Act
        ClubRecords clubRecords = await GetRecordsAsync(_clubSlug);
        ClubRecords otherClubRecords = await GetRecordsAsync(_otherClubSlug);

        // Assert
        clubRecords.Holders.Select(h => h.AthleteSlug).ShouldContain(_transferredSlug);
        otherClubRecords.Holders.Select(h => h.AthleteSlug).ShouldBe([_otherClubLifterSlug]);
    }

    [Fact]
    public async Task ListsHolderRecordsMatchingAthleteCurrentRecords()
    {
        // Arrange
        List<AthleteRecord>? athleteRecords = await _httpClient.GetFromJsonAsync<List<AthleteRecord>>(
            $"/athletes/{_transferredSlug}/records", CancellationToken.None);

        // Act
        ClubRecords records = await GetRecordsAsync(_clubSlug);

        // Assert
        ClubRecordHolder holder = records.Holders.Single(h => h.AthleteSlug == _transferredSlug);
        holder.Records.Count.ShouldBe(athleteRecords.ShouldNotBeNull().Count(r => r.Type.Length > 0));
        holder.Lifts.ShouldBe(["Hnébeygja", "Bekkpressa", "Réttstöðulyfta", "Samtala"]);
        holder.Records.ShouldAllBe(r => r.AgeCategory == "Opinn flokkur");
    }

    [Fact]
    public async Task ExcludesSupersededRecords()
    {
        // Act
        ClubRecords records = await GetRecordsAsync(_clubSlug);

        // Assert
        ClubRecordHolder holder = records.Holders.Single(h => h.AthleteSlug == _supersededSlug);
        holder.Lifts.ShouldNotContain("Hnébeygja");
        holder.Records.ShouldNotContain(r => r.Lift == "Hnébeygja");
        holder.Records.ShouldContain(r => r.Lift == "Réttstöðulyfta" && r.Weight == 200m);
    }

    [Fact]
    public async Task IncludesStandardWithLifter_AndExcludesStandardWithoutLifter()
    {
        // Act
        ClubRecords records = await GetRecordsAsync(_clubSlug);

        // Assert
        List<decimal> weights = records.Holders.SelectMany(h => h.Records).Select(r => r.Weight).ToList();
        weights.ShouldContain(StandardWithLifterWeight);
        weights.ShouldNotContain(StandardWithoutLifterWeight);
    }

    [Fact]
    public async Task GroupsClassicRecordsBeforeEquipped_InLiftOrder()
    {
        // Act
        ClubRecords records = await GetRecordsAsync(_clubSlug);

        // Assert
        ClubRecordHolder holder = records.Holders.Single(h => h.AthleteSlug == _transferredSlug);
        holder.Records.Select(r => r.IsClassic).Distinct().ShouldBe([true, false]);
        holder.Records.Where(r => !r.IsClassic).ShouldAllBe(r => r.MeetSlug == _meetSlugs[2]);
        List<string> classicLifts = holder.Records.Where(r => r.IsClassic).Select(r => r.Lift).ToList();
        classicLifts.ShouldBe(classicLifts.OrderBy(LiftOrder).ToList());
    }

    [Fact]
    public async Task OrdersHoldersByRecordCount()
    {
        // Act
        ClubRecords records = await GetRecordsAsync(_clubSlug);

        // Assert
        records.Holders.Select(h => h.AthleteSlug).ShouldBe([_transferredSlug, _supersededSlug]);
        records.Holders[0].Records.Count.ShouldBeGreaterThan(records.Holders[1].Records.Count);
    }

    [Fact]
    public async Task OrdersHoldersWithEqualRecordCountsByName()
    {
        // Act
        ClubRecords records = await GetRecordsAsync(_tieClubSlug);

        // Assert
        records.Holders.Select(h => h.Records.Count).Distinct().Count().ShouldBe(1);
        records.Holders.Select(h => h.AthleteSlug).ShouldBe([_tieFirstByNameSlug, _tieSecondByNameSlug]);
    }

    [Fact]
    public async Task ExcludesTotalWilksAndTotalIpfPointsRecords()
    {
        // Act
        ClubRecords records = await GetRecordsAsync(_clubSlug);

        // Assert
        List<decimal> weights = records.Holders.SelectMany(h => h.Records).Select(r => r.Weight).ToList();
        weights.ShouldNotContain(TotalWilksWeight);
        weights.ShouldNotContain(TotalIpfPointsWeight);
    }

    private static int LiftOrder(string lift) =>
        lift switch
        {
            "Hnébeygja" => 1,
            "Bekkpressa" => 2,
            "Réttstöðulyfta" => 3,
            "Samtala" => 4,
            "Bekkpressa (stök grein)" => 5,
            "Réttstöðulyfta (stök grein)" => 6,
            _ => 99,
        };

    private async Task<ClubRecords> GetRecordsAsync(string clubSlug)
    {
        ClubRecords? records = await _httpClient.GetFromJsonAsync<ClubRecords>(
            $"{BasePath}/{clubSlug}/records", CancellationToken.None);

        return records.ShouldNotBeNull();
    }

    private async Task SeedStandardsAsync(int participationId)
    {
        // Standards have no write endpoint, so they are seeded with SQL.
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

        int deadliftAttemptId = await dbContext.Set<Attempt>()
            .Where(a => a.ParticipationId == participationId)
            .Where(a => a.Discipline == Discipline.Deadlift)
            .Select(a => a.AttemptId)
            .SingleAsync(CancellationToken.None);

        int era = TestSeedConstants.Era.CurrentId;
        int open = TestSeedConstants.AgeCategory.OpenId;
        int weight63 = TestSeedConstants.WeightCategory.Id63Kg;
        int weight93 = TestSeedConstants.WeightCategory.Id93Kg;
        string date = $"{MeetYear}-03-15";

        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES ({era}, {open}, {weight63}, 3, {StandardWithLifterWeight}, {date}, 1, {deadliftAttemptId}, 1, 1, {TestCreatedBy})
            """);
        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES ({era}, {open}, {weight93}, 1, {StandardWithoutLifterWeight}, {date}, 1, NULL, 1, 1, {TestCreatedBy})
            """);
    }

    private async Task SeedPointsRecordsAsync(int participationId)
    {
        // Points records exist only in legacy data; record computation never writes them.
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

        int deadliftAttemptId = await dbContext.Set<Attempt>()
            .Where(a => a.ParticipationId == participationId)
            .Where(a => a.Discipline == Discipline.Deadlift)
            .Select(a => a.AttemptId)
            .SingleAsync(CancellationToken.None);

        int era = TestSeedConstants.Era.CurrentId;
        int open = TestSeedConstants.AgeCategory.OpenId;
        int weight93 = TestSeedConstants.WeightCategory.Id93Kg;
        string date = $"{MeetYear}-03-15";

        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES ({era}, {open}, {weight93}, 7, {TotalWilksWeight}, {date}, 0, {deadliftAttemptId}, 1, 1, {TestCreatedBy})
            """);
        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES ({era}, {open}, {weight93}, 8, {TotalIpfPointsWeight}, {date}, 0, {deadliftAttemptId}, 1, 1, {TestCreatedBy})
            """);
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

    private async Task<string> CreateAthleteAsync(string prefix, int clubId, string gender = "m")
    {
        string firstName = $"{prefix}{_suffix}";
        string lastName = "Clubrec";

        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithGender(gender)
            .WithDateOfBirth(new DateOnly(1990, 6, 15))
            .WithClubId(clubId)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> CreateMeetAsync(DateOnly startDate, bool isRaw = true)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithIsRaw(isRaw)
            .WithPublishedResults(true)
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

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        int participationId = result!.ParticipationId;
        _participations.Add((meetId, participationId));

        return participationId;
    }

    private async Task RecordFullTotalAsync(int meetId, int participationId, decimal squat, decimal bench, decimal deadlift)
    {
        await RecordAttemptAsync(meetId, participationId, Discipline.Squat, squat);
        await RecordAttemptAsync(meetId, participationId, Discipline.Bench, bench);
        await RecordAttemptAsync(meetId, participationId, Discipline.Deadlift, deadlift);
        await _channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
    }

    private async Task RecordAttemptAsync(int meetId, int participationId, Discipline discipline, decimal weight)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
    }
}
