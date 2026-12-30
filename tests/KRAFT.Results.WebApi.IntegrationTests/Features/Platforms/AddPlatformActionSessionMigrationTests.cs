using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.Tests.Shared;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class AddPlatformActionSessionMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261230115045_AddBenchLiftOff";
    private const string TestedMigration = "20261230194658_AddPlatformActionSession";

    private const int MeetId = 501;
    private const int SessionId = 71;
    private const int FirstPlatform = 1;
    private const int SecondPlatform = 2;

    private const int InAGroup = 1;
    private const int WithoutAGroup = 2;
    private const int OnAnotherPlatform = 3;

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
        await InsertActionAsync(InAGroup, groupId: 11);
        await InsertActionAsync(WithoutAGroup, groupId: null);
        await InsertActionAsync(OnAnotherPlatform, groupId: 12);

        await _dbContext.GetService<IMigrator>().MigrateAsync(TestedMigration);
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Theory]
    [InlineData(InAGroup, SessionId)]
    [InlineData(WithoutAGroup, null)]
    [InlineData(OnAnotherPlatform, null)]
    public async Task GivesAStoredActionItsLiftersSession_OnlyWhileTheLifterIsOnThePlatform(int participationId, int? sessionId)
    {
        // Act
        int? stored = await _dbContext.Database
            .SqlQuery<int?>($"SELECT LiftingSessionId AS Value FROM dbo.PlatformActions WHERE ParticipationId = {participationId}")
            .SingleAsync(TestContext.Current.CancellationToken);

        // Assert
        stored.ShouldBe(sessionId);
    }

    [Fact]
    public async Task Down_DropsTheColumn()
    {
        // Act
        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);

        // Assert
        int columns = await _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.columns WHERE object_id = OBJECT_ID('dbo.PlatformActions') AND name = 'LiftingSessionId'")
            .SingleAsync(TestContext.Current.CancellationToken);
        columns.ShouldBe(0);
    }

    private async Task InsertMeetAsync() =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar, IsInternational, AgeGroups)
            VALUES ({MeetId}, N'Sýnimót', 'synimot', NULL, '2027-04-24', '2027-04-24', 1, 0, 1, 1, 1, 0, 0, 1, 1, 1, 0, 2);
            SET IDENTITY_INSERT Meets OFF;

            SET IDENTITY_INSERT Platforms ON;
            INSERT INTO Platforms (PlatformId, MeetId, Number, DisplayKey)
            VALUES ({FirstPlatform}, {MeetId}, 1, 'migration-test-display-key-1'), ({SecondPlatform}, {MeetId}, 2, 'migration-test-display-key-2');
            SET IDENTITY_INSERT Platforms OFF;

            SET IDENTITY_INSERT LiftingSessions ON;
            INSERT INTO LiftingSessions (LiftingSessionId, MeetId, Number, Day) VALUES ({SessionId}, {MeetId}, 1, '2027-04-24');
            SET IDENTITY_INSERT LiftingSessions OFF;

            SET IDENTITY_INSERT LiftingGroups ON;
            INSERT INTO LiftingGroups (LiftingGroupId, MeetId, PlatformId, LiftingSessionId, Number)
            VALUES (11, {MeetId}, {FirstPlatform}, {SessionId}, 1), (12, {MeetId}, {SecondPlatform}, {SessionId}, 2);
            SET IDENTITY_INSERT LiftingGroups OFF;
            """);

    // A lifter now in the given group, called on the first platform.
    private async Task InsertActionAsync(int participationId, int? groupId) =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Athletes ON;
            INSERT INTO Athletes (AthleteId, Firstname, Lastname, DateOfBirth, Gender, CountryCode, Slug)
            VALUES ({participationId}, N'Prufa', CONCAT(N'Lyftari ', {participationId}), '1990-01-01', 'm', {TestSeedConstants.Country.Code}, CONCAT('prufa-', {participationId}));
            SET IDENTITY_INSERT Athletes OFF;

            SET IDENTITY_INSERT Participations ON;
            INSERT INTO Participations (ParticipationId, AthleteId, MeetId, Weight, WeightCategoryId, AgeCategoryId, Place, Disqualified, Squat, Benchpress, Deadlift, Total, Wilks, IPFPoints, LotNo, LiftingGroupId)
            VALUES ({participationId}, {participationId}, {MeetId}, 80.5, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, {participationId}, {groupId});
            SET IDENTITY_INSERT Participations OFF;

            INSERT INTO PlatformActions (PlatformId, Kind, ParticipationId, DisciplineId, Round, CreatedBy, CreatedAt)
            VALUES ({FirstPlatform}, 'BarReady', {participationId}, 1, 1, 'seed', '2027-04-24T11:00:00');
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
}
