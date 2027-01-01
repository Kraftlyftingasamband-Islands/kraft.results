using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.Tests.Shared;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Attempts;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class MakeAttemptRoundUniqueMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261230194658_AddPlatformActionSession";
    private const string TestedMigration = "20270101171219_MakeAttemptRoundUnique";
    private const string IndexName = "IX_Attempts_ParticipationId_DisciplineId_Round";

    private static readonly StoredAttempt[] Attempts =
    [
        new(1, 1, 1, 200m, true),
        new(1, 1, 2, 210m, false),
        new(1, 1, 3, 210m, true),
        new(1, 1, 4, 0m, true),
        new(1, 2, 1, 130m, false),
        new(1, 3, 4, 262.5m, true),
        new(2, 1, 1, 200m, true),
        new(2, 1, 4, 220m, false),
    ];

    private readonly string _databaseName = $"kraft_test_{Guid.NewGuid():N}";
    private ResultsDbContext _dbContext = null!;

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
        await InsertMeetAsync();
        await InsertLifterAsync(1);
        await InsertLifterAsync(2);

        foreach (StoredAttempt attempt in Attempts)
        {
            await InsertAttemptAsync(attempt);
        }

        await _dbContext.GetService<IMigrator>().MigrateAsync(TestedMigration);
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task KeepsEveryAttemptsWeightAndResult()
    {
        // Act
        List<StoredAttempt> stored = await _dbContext.Database
            .SqlQuery<StoredAttempt>($"SELECT ParticipationId, DisciplineId, Round, Weight, Good FROM dbo.Attempts")
            .ToListAsync(TestContext.Current.CancellationToken);

        // Assert
        stored.ShouldBe(Attempts, ignoreOrder: true);
    }

    [Fact]
    public async Task RefusesAnotherCopyOfEveryStoredAttempt()
    {
        foreach (StoredAttempt attempt in Attempts)
        {
            // Act
            SqlException exception = await Should.ThrowAsync<SqlException>(() => InsertAttemptAsync(attempt with { Weight = 50m }));

            // Assert
            exception.Message.ShouldContain(IndexName);
        }
    }

    [Fact]
    public async Task Down_DropsTheIndex()
    {
        // Arrange
        int before = await CountIndexesAsync();

        // Act
        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);

        // Assert
        before.ShouldBe(1);
        (await CountIndexesAsync()).ShouldBe(0);
    }

    private Task<int> CountIndexesAsync() =>
        _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Attempts') AND name = {IndexName} AND is_unique = 1 AND has_filter = 0")
            .SingleAsync(TestContext.Current.CancellationToken);

    private async Task InsertMeetAsync() =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar, IsInternational, AgeGroups)
            VALUES (1, N'Sýnimót', 'synimot', NULL, '2025-03-15', '2025-03-15', 1, 1, 1, 1, 1, 0, 0, 1, 1, 1, 0, 2);
            SET IDENTITY_INSERT Meets OFF;
            """);

    private async Task InsertLifterAsync(int id) =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Athletes ON;
            INSERT INTO Athletes (AthleteId, Firstname, Lastname, DateOfBirth, Gender, CountryCode, Slug)
            VALUES ({id}, N'Prufa', CONCAT(N'Lyftari ', {id}), '1990-01-01', 'm', {TestSeedConstants.Country.Code}, CONCAT('prufa-', {id}));
            SET IDENTITY_INSERT Athletes OFF;

            SET IDENTITY_INSERT Participations ON;
            INSERT INTO Participations (ParticipationId, AthleteId, MeetId, Weight, WeightCategoryId, AgeCategoryId, Place, Disqualified, Squat, Benchpress, Deadlift, Total, Wilks, IPFPoints, LotNo)
            VALUES ({id}, {id}, 1, 80.5, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, {id});
            SET IDENTITY_INSERT Participations OFF;
            """);

    private async Task InsertAttemptAsync(StoredAttempt attempt) =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO Attempts (ParticipationId, DisciplineId, Round, Weight, Good)
            VALUES ({attempt.ParticipationId}, {attempt.DisciplineId}, {attempt.Round}, {attempt.Weight}, {attempt.Good});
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

    private sealed record class StoredAttempt(int ParticipationId, byte DisciplineId, short Round, decimal Weight, bool Good);
}
