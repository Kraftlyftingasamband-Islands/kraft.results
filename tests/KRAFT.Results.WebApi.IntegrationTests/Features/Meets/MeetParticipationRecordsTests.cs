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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(MeetParticipationRecordsTestsCollection))]
public sealed class MeetParticipationRecordsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Open = "Opinn flokkur";

    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private HttpClient _authorizedHttpClient = null!;
    private RecordComputationChannel _channel = null!;
    private int _firstMeetId;
    private string _firstMeetSlug = string.Empty;
    private int _secondMeetId;
    private string _secondMeetSlug = string.Empty;
    private int _pullParticipationId;
    private int _weakParticipationId;
    private int _fourthParticipationId;
    private string _thirdMeetSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        (_authorizedHttpClient, _channel) = fixture.CreateAuthorizedHttpClientWithRecordComputation();

        (_firstMeetId, _firstMeetSlug) = await CreateMeetAsync(new DateOnly(2026, 1, 10));
        (_secondMeetId, _secondMeetSlug) = await CreateMeetAsync(new DateOnly(2026, 2, 10));

        // First meet sets the open 83 kg records: squat 300, bench 200, deadlift 160, total 660.
        string strongSlug = await CreateAthleteAsync("Strong", new DateOnly(1990, 1, 1));
        int strongId = await AddParticipantAsync(_firstMeetId, strongSlug, 82.0m, "open");
        await RecordFullTotalAsync(_firstMeetId, strongId, 300.0m, 200.0m, 160.0m);

        // Born 1960: masters3 in 2026, so records cascade to masters3, masters2, masters1 and open (93 kg).
        string mastersSlug = await CreateAthleteAsync("Masters", new DateOnly(1960, 1, 1));
        int mastersId = await AddParticipantAsync(_firstMeetId, mastersSlug, 88.0m, "masters3");
        await RecordFullTotalAsync(_firstMeetId, mastersId, 100.0m, 60.0m, 120.0m);

        // Second meet. Deadlift 170 beats 160, but total 250 stays under 660: lift record only.
        string pullSlug = await CreateAthleteAsync("Pull", new DateOnly(1990, 1, 1));
        _pullParticipationId = await AddParticipantAsync(_secondMeetId, pullSlug, 82.0m, "open");
        await RecordFullTotalAsync(_secondMeetId, _pullParticipationId, 50.0m, 30.0m, 170.0m);

        // Deadlift 150 stays under 160, but total 670 beats 660: total record only on the deadlift.
        string totalSlug = await CreateAthleteAsync("Total", new DateOnly(1990, 1, 1));
        int totalId = await AddParticipantAsync(_secondMeetId, totalSlug, 82.0m, "open");
        await RecordFullTotalAsync(_secondMeetId, totalId, 310.0m, 210.0m, 150.0m);

        // Every lift and the total stay under the open 83 kg records: no record of its own.
        string weakSlug = await CreateAthleteAsync("Weak", new DateOnly(1990, 1, 1));
        _weakParticipationId = await AddParticipantAsync(_secondMeetId, weakSlug, 82.0m, "open");
        await RecordFullTotalAsync(_secondMeetId, _weakParticipationId, 40.0m, 20.0m, 100.0m);

        // Third meet. Rounds 1-3 stay under the records; a good 4th deadlift of 200 beats 170.
        int thirdMeetId;
        (thirdMeetId, _thirdMeetSlug) = await CreateMeetAsync(new DateOnly(2026, 3, 10));
        string fourthSlug = await CreateAthleteAsync("Fourth", new DateOnly(1990, 1, 1));
        _fourthParticipationId = await AddParticipantAsync(thirdMeetId, fourthSlug, 82.0m, "open");
        await RecordFullTotalAsync(thirdMeetId, _fourthParticipationId, 40.0m, 20.0m, 100.0m);

        await InsertRecordsComputationDoesNotProduceAsync();
        await InsertFourthAttemptDeadliftRecordAsync();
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

        _authorizedHttpClient.Dispose();
        _unauthorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task AttemptWithOnlyTotalRecord_IsNotRecord_AndTotalIsRecord()
    {
        // Act
        MeetParticipation total = await GetParticipationAsync(_secondMeetSlug, "Total");

        // Assert
        MeetAttempt deadlift = GetAttempt(total, Discipline.Deadlift);
        deadlift.IsRecord.ShouldBeFalse();
        deadlift.RecordAgeCategories.ShouldBeEmpty();
        deadlift.SingleLiftRecordAgeCategories.ShouldBeEmpty();
        total.IsTotalRecord.ShouldBeTrue();
        total.TotalRecordAgeCategories.ShouldBe([Open]);
    }

    [Fact]
    public async Task AttemptWithOnlyLiftRecord_IsRecord_AndTotalIsNotRecord()
    {
        // Act
        MeetParticipation pull = await GetParticipationAsync(_secondMeetSlug, "Pull");

        // Assert
        MeetAttempt deadlift = GetAttempt(pull, Discipline.Deadlift);
        deadlift.IsRecord.ShouldBeTrue();
        deadlift.RecordAgeCategories.ShouldBe([Open]);
        deadlift.SingleLiftRecordAgeCategories.ShouldBe([Open]);
        pull.IsTotalRecord.ShouldBeFalse();
        pull.TotalRecordAgeCategories.ShouldBeEmpty();
    }

    [Fact]
    public async Task AttemptWithLiftAndTotalRecord_IsRecord_AndTotalIsRecord()
    {
        // Act
        MeetParticipation strong = await GetParticipationAsync(_firstMeetSlug, "Strong");

        // Assert
        MeetAttempt deadlift = GetAttempt(strong, Discipline.Deadlift);
        deadlift.IsRecord.ShouldBeTrue();
        deadlift.RecordAgeCategories.ShouldBe([Open]);
        deadlift.SingleLiftRecordAgeCategories.ShouldBe([Open]);
        strong.TotalRecordAgeCategories.ShouldBe([Open]);
    }

    [Fact]
    public async Task SquatRecord_HasNoSingleLiftCategories()
    {
        // Act
        MeetParticipation strong = await GetParticipationAsync(_firstMeetSlug, "Strong");

        // Assert
        MeetAttempt squat = GetAttempt(strong, Discipline.Squat);
        squat.RecordAgeCategories.ShouldBe([Open]);
        squat.SingleLiftRecordAgeCategories.ShouldBeEmpty();
    }

    [Fact]
    public async Task RecordsInSeveralAgeCategories_ListEveryCategoryInIcelandic_OpenFirst()
    {
        // Act
        MeetParticipation masters = await GetParticipationAsync(_firstMeetSlug, "Masters");

        // Assert
        string[] expected = [Open, "Öldungaflokkur 1", "Öldungaflokkur 2", "Öldungaflokkur 3"];
        MeetAttempt bench = GetAttempt(masters, Discipline.Bench);
        bench.RecordAgeCategories.ShouldBe(expected);
        bench.SingleLiftRecordAgeCategories.ShouldBe(expected);
        masters.TotalRecordAgeCategories.ShouldBe(expected);
    }

    [Fact]
    public async Task StandardAndPointsRecords_DoNotMarkTheAttempt()
    {
        // Act
        MeetParticipation pull = await GetParticipationAsync(_secondMeetSlug, "Pull");

        // Assert
        MeetAttempt squat = GetAttempt(pull, Discipline.Squat);
        squat.IsRecord.ShouldBeFalse();
        squat.RecordAgeCategories.ShouldBeEmpty();
        squat.SingleLiftRecordAgeCategories.ShouldBeEmpty();
    }

    [Fact]
    public async Task HasRecord_IsTrue_WhenParticipationHoldsOnlyALiftRecord()
    {
        // Act
        MeetParticipation pull = await GetParticipationAsync(_secondMeetSlug, "Pull");

        // Assert
        pull.HasRecord.ShouldBeTrue();
    }

    [Fact]
    public async Task HasRecord_IsTrue_WhenParticipationHoldsOnlyATotalRecord()
    {
        // Act
        MeetParticipation total = await GetParticipationAsync(_secondMeetSlug, "Total");

        // Assert
        total.HasRecord.ShouldBeTrue();
    }

    [Fact]
    public async Task HasRecord_IsFalse_WhenParticipationHoldsOnlyStandardAndPointsRecords()
    {
        // Act
        MeetParticipation weak = await GetParticipationAsync(_secondMeetSlug, "Weak");

        // Assert
        weak.HasRecord.ShouldBeFalse();
    }

    [Fact]
    public async Task HasRecord_IsTrue_WhenOnlyRecordIsOnAGoodFourthAttempt()
    {
        // Act
        MeetParticipation fourth = await GetParticipationAsync(_thirdMeetSlug, "Fourth");

        // Assert
        fourth.HasRecord.ShouldBeTrue();
        fourth.IsTotalRecord.ShouldBeFalse();
        fourth.Attempts.ShouldNotContain(a => a.IsRecord);
    }

    [Fact]
    public async Task SingleParticipationEndpoint_ReturnsSameRecordData_AsListEndpoint()
    {
        // Arrange
        List<MeetParticipation> list = [
            .. await GetParticipationsAsync(_firstMeetSlug),
            .. await GetParticipationsAsync(_secondMeetSlug),
        ];

        foreach (MeetParticipation fromList in list)
        {
            // Act
            MeetParticipation? single = await _authorizedHttpClient.GetFromJsonAsync<MeetParticipation>(
                $"/meets/{fromList.MeetId}/participations/{fromList.ParticipationId}",
                CancellationToken.None);

            // Assert
            single.ShouldNotBeNull();
            single.TotalRecordAgeCategories.ShouldBe(fromList.TotalRecordAgeCategories);
            foreach (MeetAttempt listAttempt in fromList.Attempts)
            {
                MeetAttempt singleAttempt = single.Attempts
                    .Single(a => a.Discipline == listAttempt.Discipline && a.Round == listAttempt.Round);
                singleAttempt.RecordAgeCategories.ShouldBe(listAttempt.RecordAgeCategories);
                singleAttempt.SingleLiftRecordAgeCategories.ShouldBe(listAttempt.SingleLiftRecordAgeCategories);
            }
        }

        list.ShouldContain(p => p.IsTotalRecord);
        list.SelectMany(p => p.Attempts).ShouldContain(a => a.IsRecord);
    }

    private static MeetAttempt GetAttempt(MeetParticipation participation, Discipline discipline) =>
        participation.Attempts.Single(a => a.Discipline == discipline && a.Round == 1);

    private async Task<MeetParticipation> GetParticipationAsync(string meetSlug, string firstName)
    {
        List<MeetParticipation> participations = await GetParticipationsAsync(meetSlug);
        return participations.Single(p => p.Athlete == $"{firstName} Rec{_suffix}");
    }

    private async Task<List<MeetParticipation>> GetParticipationsAsync(string meetSlug)
    {
        List<MeetParticipation>? participations = await _unauthorizedHttpClient
            .GetFromJsonAsync<List<MeetParticipation>>($"/meets/{meetSlug}/participations", CancellationToken.None);
        return participations!;
    }

    private async Task InsertRecordsComputationDoesNotProduceAsync()
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();

        int squatAttemptId = await dbContext.Set<WebApi.Features.Attempts.Attempt>()
            .Where(a => a.ParticipationId == _pullParticipationId)
            .Where(a => a.Discipline == Discipline.Squat)
            .Select(a => a.AttemptId)
            .SingleAsync(CancellationToken.None);

        int weakSquatAttemptId = await dbContext.Set<WebApi.Features.Attempts.Attempt>()
            .Where(a => a.ParticipationId == _weakParticipationId)
            .Where(a => a.Discipline == Discipline.Squat)
            .Select(a => a.AttemptId)
            .SingleAsync(CancellationToken.None);

        // No endpoint produces standards with a lifter, TotalWilks (7) or TotalIpfPoints (8) records.
        // They use the 105 kg class so they cannot start a chain the lifts above take part in.
        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES
                ({TestSeedConstants.Era.CurrentId}, {TestSeedConstants.AgeCategory.OpenId}, {TestSeedConstants.WeightCategory.Id105Kg}, 1, 40.0, '2026-02-10', 1, {squatAttemptId}, 1, 1, 'test-setup'),
                ({TestSeedConstants.Era.CurrentId}, {TestSeedConstants.AgeCategory.OpenId}, {TestSeedConstants.WeightCategory.Id105Kg}, 7, 200.0, '2026-02-10', 0, {squatAttemptId}, 1, 1, 'test-setup'),
                ({TestSeedConstants.Era.CurrentId}, {TestSeedConstants.AgeCategory.OpenId}, {TestSeedConstants.WeightCategory.Id105Kg}, 8, 50.0, '2026-02-10', 0, {squatAttemptId}, 1, 1, 'test-setup'),
                ({TestSeedConstants.Era.CurrentId}, {TestSeedConstants.AgeCategory.OpenId}, {TestSeedConstants.WeightCategory.Id105Kg}, 1, 40.0, '2026-02-10', 1, {weakSquatAttemptId}, 0, 1, 'test-setup'),
                ({TestSeedConstants.Era.CurrentId}, {TestSeedConstants.AgeCategory.OpenId}, {TestSeedConstants.WeightCategory.Id105Kg}, 7, 160.0, '2026-02-10', 0, {weakSquatAttemptId}, 0, 1, 'test-setup'),
                ({TestSeedConstants.Era.CurrentId}, {TestSeedConstants.AgeCategory.OpenId}, {TestSeedConstants.WeightCategory.Id105Kg}, 8, 30.0, '2026-02-10', 0, {weakSquatAttemptId}, 0, 1, 'test-setup')
            """);
    }

    // The attempt endpoint accepts rounds 1-3 only, so a legacy 4th attempt and the lift record
    // the record rebuild gives it are written directly.
    private async Task InsertFourthAttemptDeadliftRecordAsync()
    {
        await fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Attempts (ParticipationId, DisciplineId, Round, Weight, Good, CreatedBy, ModifiedBy)
            VALUES ({_fourthParticipationId}, {(int)Discipline.Deadlift}, 4, 200.0, 1, 'test-setup', 'test-setup');

            INSERT INTO Records (EraId, AgeCategoryId, WeightCategoryId, RecordCategoryId, Weight, Date, IsStandard, AttemptId, IsCurrent, IsRaw, CreatedBy)
            VALUES ({TestSeedConstants.Era.CurrentId}, {TestSeedConstants.AgeCategory.OpenId}, {TestSeedConstants.WeightCategory.Id83Kg}, 3, 200.0, '2026-03-10', 0, SCOPE_IDENTITY(), 0, 1, 'test-setup');
            """);
    }

    private async Task<(int MeetId, string Slug)> CreateMeetAsync(DateOnly startDate)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithIsRaw(true)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);

        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{slug}", CancellationToken.None);
        return (details!.MeetId, slug);
    }

    private async Task<string> CreateAthleteAsync(string firstName, DateOnly dateOfBirth)
    {
        string lastName = $"Rec{_suffix}";
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithDateOfBirth(dateOfBirth)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> AddParticipantAsync(int meetId, string athleteSlug, decimal bodyWeight, string ageCategorySlug)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(bodyWeight)
            .WithAgeCategorySlug(ageCategorySlug)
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
            .WithGood(true)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
            command,
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}
