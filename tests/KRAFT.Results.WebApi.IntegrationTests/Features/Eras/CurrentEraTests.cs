using System.Globalization;
using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Eras;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Eras;

public sealed class CurrentEraTests(CurrentEraTests.Results results) : IClassFixture<CurrentEraTests.Results>
{
    private const string BoardPath = "/records?gender=m&ageCategory=open";
    private const string FirstEraInJune = "2027-06-15T12:00:00Z";
    private const string LastMomentOfFirstEra = "2027-12-31T23:59:59Z";
    private const string FirstMomentOfSecondEra = "2028-01-01T00:00:00Z";

    private static readonly DateOnly FirstEraMeetDate = new(2025, 3, 15);
    private static readonly DateOnly SecondEraMeetDate = new(2028, 3, 15);

    [Theory]
    [InlineData(FirstEraInJune, "83,93")]
    [InlineData(LastMomentOfFirstEra, "83,93")]
    [InlineData(FirstMomentOfSecondEra, "83,105")]
    [InlineData("2099-12-31T23:59:59Z", "83,105")]
    [InlineData("2100-06-15T12:00:00Z", "83,105")]
    public async Task BoardWithoutEra_ListsTheWeightClassesOfTheCurrentEra(string now, string expected)
    {
        // Act
        List<RecordGroup> groups = await GetAsync<List<RecordGroup>>(now, BoardPath);

        // Assert
        string.Join(',', groups[0].Records.Select(r => r.WeightCategory)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(FirstEraInJune, TwoEraDatabase.SecondEraSlug, "83,105")]
    [InlineData(FirstMomentOfSecondEra, TwoEraDatabase.FirstEraSlug, "83,93")]
    public async Task BoardOfAnotherEra_ListsThatErasWeightClasses(string now, string era, string expected)
    {
        // Act
        List<RecordGroup> groups = await GetAsync<List<RecordGroup>>(now, $"{BoardPath}&era={era}");

        // Assert
        string.Join(',', groups[0].Records.Select(r => r.WeightCategory)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(FirstEraInJune, "93-m", HttpStatusCode.OK)]
    [InlineData(FirstEraInJune, "105-m", HttpStatusCode.NotFound)]
    [InlineData(LastMomentOfFirstEra, "93-m", HttpStatusCode.OK)]
    [InlineData(FirstMomentOfSecondEra, "105-m", HttpStatusCode.OK)]
    [InlineData(FirstMomentOfSecondEra, "93-m", HttpStatusCode.NotFound)]
    public async Task HistoryWithoutEra_IsThatOfTheCurrentEra(string now, string weightClass, HttpStatusCode expected)
    {
        // Arrange
        await using WebApplicationFactory<Program> host = results.Database.CreateHostAt(Parse(now));
        using HttpClient client = host.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync($"/records/m/open/{weightClass}/total/history", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(expected);
    }

    [Theory]
    [InlineData(FirstEraInJune, true)]
    [InlineData(LastMomentOfFirstEra, true)]
    [InlineData(FirstMomentOfSecondEra, false)]
    public async Task AthleteRecords_AreThoseOfTheCurrentEra(string now, bool isClassic)
    {
        // Act
        List<AthleteRecord> records = await GetAsync<List<AthleteRecord>>(now, $"/athletes/{TestSeedConstants.Athlete.Slug}/records");

        // Assert
        records.Select(r => r.IsClassic).Distinct().ShouldBe([isClassic]);
    }

    [Theory]
    [InlineData(FirstEraInJune, true)]
    [InlineData(LastMomentOfFirstEra, true)]
    [InlineData(FirstMomentOfSecondEra, false)]
    public async Task PersonalBests_MatchRecordsOfTheCurrentEraOnly(string now, bool isClassic)
    {
        // Act
        List<AthletePersonalBest> personalBests = await GetAsync<List<AthletePersonalBest>>(
            now,
            $"/athletes/{TestSeedConstants.Athlete.Slug}/personalbests");

        // Assert
        List<AthletePersonalBest> matched = personalBests.Where(p => p.Matches.Count > 0).ToList();
        matched.Select(p => p.IsClassic).Distinct().ShouldBe([isClassic]);
        matched.Count.ShouldBe(4);
    }

    [Theory]
    [InlineData(FirstEraInJune, true)]
    [InlineData(LastMomentOfFirstEra, true)]
    [InlineData(FirstMomentOfSecondEra, false)]
    public async Task ResultMarks_AreThoseOfTheCurrentEra(string now, bool isClassic)
    {
        // Act
        List<AthleteParticipation> participations = await GetAsync<List<AthleteParticipation>>(
            now,
            $"/athletes/{TestSeedConstants.Athlete.Slug}/participations");

        // Assert
        participations.Where(p => p.CurrentRecordDisciplines.Count > 0).Select(p => p.IsClassic).ShouldBe([isClassic]);
    }

    [Theory]
    [InlineData(FirstEraInJune, true)]
    [InlineData(LastMomentOfFirstEra, true)]
    [InlineData(FirstMomentOfSecondEra, false)]
    public async Task ClubRecords_AreThoseOfTheCurrentEra(string now, bool isClassic)
    {
        // Act
        ClubRecords clubRecords = await GetAsync<ClubRecords>(now, $"/teams/{TestSeedConstants.Club.Slug}/records");

        // Assert
        clubRecords.Holders.SelectMany(h => h.Records).Select(r => r.IsClassic).Distinct().ShouldBe([isClassic]);
    }

    [Theory]
    [InlineData(FirstEraInJune, TwoEraDatabase.FirstEraSlug)]
    [InlineData(LastMomentOfFirstEra, TwoEraDatabase.FirstEraSlug)]
    [InlineData(FirstMomentOfSecondEra, TwoEraDatabase.SecondEraSlug)]
    public async Task Eras_MarkExactlyTheCurrentEra(string now, string expected)
    {
        // Act
        List<EraSummary> eras = await GetAsync<List<EraSummary>>(now, "/eras");

        // Assert
        eras.Where(e => e.IsCurrent).Select(e => e.Slug).ShouldBe([expected]);
    }

    [Theory]
    [InlineData(LastMomentOfFirstEra, TwoEraDatabase.FirstEraSlug)]
    [InlineData(FirstMomentOfSecondEra, $"{TwoEraDatabase.FirstEraSlug},{TwoEraDatabase.SecondEraSlug}")]
    public async Task Eras_LeaveOutErasThatHaveNotStarted(string now, string expected)
    {
        // Act
        List<EraSummary> eras = await GetAsync<List<EraSummary>>(now, "/eras");

        // Assert
        string.Join(',', eras.Select(e => e.Slug)).ShouldBe(expected);
    }

    [Fact]
    public async Task NoEraIsCurrent_BeforeTheFirstEraStarts()
    {
        // Arrange
        const string Now = "2018-12-31T12:00:00Z";

        // Act
        List<EraSummary> eras = await GetAsync<List<EraSummary>>(Now, "/eras");
        List<RecordGroup> groups = await GetAsync<List<RecordGroup>>(Now, BoardPath);
        List<AthleteRecord> athleteRecords = await GetAsync<List<AthleteRecord>>(Now, $"/athletes/{TestSeedConstants.Athlete.Slug}/records");
        ClubRecords clubRecords = await GetAsync<ClubRecords>(Now, $"/teams/{TestSeedConstants.Club.Slug}/records");

        // Assert
        eras.ShouldBeEmpty();
        groups.ShouldBeEmpty();
        athleteRecords.ShouldBeEmpty();
        clubRecords.Holders.ShouldBeEmpty();
    }

    private static DateTimeOffset Parse(string now) => DateTimeOffset.Parse(now, CultureInfo.InvariantCulture);

    private async Task<T> GetAsync<T>(string now, string path)
        where T : class
    {
        await using WebApplicationFactory<Program> host = results.Database.CreateHostAt(Parse(now));
        using HttpClient client = host.CreateClient();

        T? response = await client.GetFromJsonAsync<T>(path, CancellationToken.None);

        return response.ShouldNotBeNull();
    }

    /// <summary>
    /// One classic result in the first era and one equipped result in the second, so an answer shows which era it came from.
    /// </summary>
    public sealed class Results(SqlServerFixture sqlServer) : IAsyncLifetime
    {
        private TwoEraDatabase _database = null!;

        internal TwoEraDatabase Database => _database;

        public async ValueTask InitializeAsync()
        {
            _database = await TwoEraDatabase.CreateAsync(sqlServer);

            await using WebApplicationFactory<Program> host = _database.Factory.WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services =>
                {
                    services.AddAuthentication(TestAuthHandler.SchemeName)
                        .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, options => { });
                    services.Remove(services.Single(d => d.ImplementationType == typeof(DiscardingRecordComputationReader)
                        && d.ServiceType == typeof(IHostedService)));
                    services.AddHostedService<RecordComputationWorker>();
                }));
            using HttpClient client = host.CreateClient();
            RecordComputationChannel channel = host.Services.GetRequiredService<RecordComputationChannel>();

            await AddResultAsync(client, channel, FirstEraMeetDate, isRaw: true);
            await AddResultAsync(client, channel, SecondEraMeetDate, isRaw: false);
        }

        public async ValueTask DisposeAsync() => await _database.DisposeAsync();

        private static async Task AddResultAsync(HttpClient client, RecordComputationChannel channel, DateOnly meetDate, bool isRaw)
        {
            CreateMeetCommand meet = new CreateMeetCommandBuilder()
                .WithStartDate(meetDate)
                .WithIsRaw(isRaw)
                .Build();
            HttpResponseMessage meetResponse = await client.PostAsJsonAsync("/meets", meet, CancellationToken.None);
            meetResponse.EnsureSuccessStatusCode();

            string meetSlug = meetResponse.Headers.Location!.ToString().TrimStart('/');
            MeetDetails? details = await client.GetFromJsonAsync<MeetDetails>($"/meets/{meetSlug}", CancellationToken.None);
            int meetId = details!.MeetId;

            HttpResponseMessage participantResponse = await client.PostAsJsonAsync(
                $"/meets/{meetId}/participants",
                new AddParticipantCommandBuilder().Build(),
                CancellationToken.None);
            participantResponse.EnsureSuccessStatusCode();
            AddParticipantResponse? participant = await participantResponse.Content
                .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);

            foreach (Discipline discipline in new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift })
            {
                HttpResponseMessage attemptResponse = await client.PutAsJsonAsync(
                    $"/meets/{meetId}/participants/{participant!.ParticipationId}/attempts/{(int)discipline}/1",
                    new RecordAttemptCommandBuilder().WithWeight(200m).Build(),
                    CancellationToken.None);
                attemptResponse.EnsureSuccessStatusCode();
            }

            await channel.WaitUntilDrainedAsync(CancellationToken.None);
        }
    }
}
