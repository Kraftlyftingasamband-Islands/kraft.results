using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;

using KRAFT.Results.Tests.Shared;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Participations;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class MakeParticipationAthleteUniqueMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20270101171219_MakeAttemptRoundUnique";
    private const string TestedMigration = "MakeParticipationAthleteUnique";
    private const string IndexName = "IX_Participations_MeetId_AthleteId";
    private const string ColumnName = "IsLegacyDuplicate";

    // Athlete 1 is three times in meet 1, athlete 2 is in two meets and athlete 3 is once in one meet.
    private static readonly Entry[] Entries =
    [
        new(1, AthleteId: 1, MeetId: 1),
        new(2, AthleteId: 2, MeetId: 1),
        new(3, AthleteId: 1, MeetId: 1),
        new(4, AthleteId: 2, MeetId: 2),
        new(5, AthleteId: 3, MeetId: 2),
        new(6, AthleteId: 1, MeetId: 1),
    ];

    private readonly string _databaseName = $"kraft_test_{Guid.NewGuid():N}";
    private ResultsDbContext _dbContext = null!;
    private string _participationsBefore = string.Empty;
    private string _attemptsBefore = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await ExecuteOnMasterAsync($"CREATE DATABASE [{_databaseName}]");

        string connectionString = new SqlConnectionStringBuilder(sqlServer.ConnectionString)
        {
            InitialCatalog = _databaseName,
        }.ConnectionString;

        _dbContext = new ResultsDbContext(new DbContextOptionsBuilder<ResultsDbContext>()
            .UseSqlServer(connectionString)
            .Options);

        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        await _dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedUsersAndRoles());
        await _dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedAgeCategories());
        await _dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedWeightCategories());

        foreach (int meetId in Entries.Select(e => e.MeetId).Distinct())
        {
            await InsertMeetAsync(meetId);
        }

        foreach (int athleteId in Entries.Select(e => e.AthleteId).Distinct())
        {
            await InsertAthleteAsync(athleteId);
        }

        foreach (Entry entry in Entries)
        {
            await InsertParticipationAsync(entry);
            await InsertAttemptsAsync(entry.ParticipationId);
        }

        _participationsBefore = await ReadParticipationsAsync();
        _attemptsBefore = await ReadAttemptsAsync();

        await _dbContext.GetService<IMigrator>().MigrateAsync(TestedMigration);
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task KeepsEveryParticipationAndAttemptWithItsValues()
    {
        // Act
        string participations = await ReadParticipationsAsync();
        string attempts = await ReadAttemptsAsync();

        // Assert
        JsonNode.Parse(participations)!.AsArray().Count.ShouldBe(Entries.Length);
        participations.ShouldBe(_participationsBefore);
        attempts.ShouldBe(_attemptsBefore);
    }

    [Fact]
    public async Task MarksOnlyTheLaterParticipationsOfAnAthleteInTheSameMeet()
    {
        // Act
        List<int> marked = await _dbContext.Database
            .SqlQuery<int>($"SELECT ParticipationId AS Value FROM dbo.Participations WHERE IsLegacyDuplicate = 1")
            .ToListAsync(TestContext.Current.CancellationToken);

        // Assert
        marked.ShouldBe([3, 6], ignoreOrder: true);
    }

    [Fact]
    public async Task RefusesEveryStoredAthleteInTheSameMeetAgain()
    {
        foreach (Entry entry in Entries)
        {
            // Act
            SqlException exception = await Should.ThrowAsync<SqlException>(() => InsertParticipationAsync(entry with { ParticipationId = entry.ParticipationId + 100 }));

            // Assert
            exception.Message.ShouldContain(IndexName);
        }
    }

    [Fact]
    public async Task Down_DropsTheIndexAndTheColumn()
    {
        // Arrange
        (int Indexes, int Columns) before = (await CountIndexesAsync(), await CountColumnsAsync());

        // Act
        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);

        // Assert
        before.ShouldBe((1, 1));
        (await CountIndexesAsync()).ShouldBe(0);
        (await CountColumnsAsync()).ShouldBe(0);
    }

    private Task<int> CountIndexesAsync() =>
        _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Participations') AND name = {IndexName} AND is_unique = 1 AND filter_definition = '([IsLegacyDuplicate]=(0))'")
            .SingleAsync(TestContext.Current.CancellationToken);

    private Task<int> CountColumnsAsync() =>
        _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Participations') AND name = {ColumnName} AND TYPE_NAME(system_type_id) = 'bit' AND is_nullable = 0")
            .SingleAsync(TestContext.Current.CancellationToken);

    // Every column of every row but the one the migration adds.
    private async Task<string> ReadParticipationsAsync()
    {
        string json = await _dbContext.Database
            .SqlQuery<string>($"SELECT (SELECT * FROM dbo.Participations ORDER BY ParticipationId FOR JSON PATH, INCLUDE_NULL_VALUES) AS Value")
            .SingleAsync(TestContext.Current.CancellationToken);
        JsonArray rows = JsonNode.Parse(json)!.AsArray();

        foreach (JsonNode? row in rows)
        {
            row!.AsObject().Remove(ColumnName);
        }

        return rows.ToJsonString();
    }

    private Task<string> ReadAttemptsAsync() =>
        _dbContext.Database
            .SqlQuery<string>($"SELECT (SELECT * FROM dbo.Attempts ORDER BY AttemptId FOR JSON PATH, INCLUDE_NULL_VALUES) AS Value")
            .SingleAsync(TestContext.Current.CancellationToken);

    private async Task InsertMeetAsync(int id) =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar, IsInternational, AgeGroups)
            VALUES ({id}, CONCAT(N'Sýnimót ', {id}), CONCAT('synimot-', {id}), NULL, '2025-03-15', '2025-03-15', 1, 1, 1, 1, 1, 0, 0, 1, 1, 1, 0, 2);
            SET IDENTITY_INSERT Meets OFF;
            """);

    private async Task InsertAthleteAsync(int id) =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Athletes ON;
            INSERT INTO Athletes (AthleteId, Firstname, Lastname, DateOfBirth, Gender, CountryCode, Slug)
            VALUES ({id}, N'Prufa', CONCAT(N'Lyftari ', {id}), '1990-01-01', 'm', {TestSeedConstants.Country.Code}, CONCAT('prufa-', {id}));
            SET IDENTITY_INSERT Athletes OFF;
            """);

    private async Task InsertParticipationAsync(Entry entry) =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Participations ON;
            INSERT INTO Participations (ParticipationId, AthleteId, MeetId, Weight, WeightCategoryId, AgeCategoryId, Place, Disqualified, Squat, Benchpress, Deadlift, Total, Wilks, IPFPoints, LotNo)
            VALUES ({entry.ParticipationId}, {entry.AthleteId}, {entry.MeetId}, {80m + entry.ParticipationId}, 1, 1, {entry.ParticipationId}, 0, {200m + entry.ParticipationId}, 130, 250, {580m + entry.ParticipationId}, 400, 85.5, {entry.ParticipationId});
            SET IDENTITY_INSERT Participations OFF;
            """);

    private async Task InsertAttemptsAsync(int participationId) =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO Attempts (ParticipationId, DisciplineId, Round, Weight, Good)
            VALUES ({participationId}, 1, 1, {200m + participationId}, 1), ({participationId}, 2, 1, 130, 0);
            """);

    private async Task ExecuteOnMasterAsync(string sql)
    {
        string masterConnectionString = new SqlConnectionStringBuilder(sqlServer.ConnectionString)
        {
            InitialCatalog = "master",
        }.ConnectionString;

        await using SqlConnection connection = new(masterConnectionString);
        await connection.OpenAsync();
        await using SqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private sealed record class Entry(int ParticipationId, int AthleteId, int MeetId);
}
