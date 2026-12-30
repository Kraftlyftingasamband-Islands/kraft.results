using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.Tests.Shared;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class AddBenchLiftOffMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261230103433_AddNominationRackSettings";
    private const string TestedMigration = "20261230115045_AddBenchLiftOff";

    private const int MeetId = 401;
    private const int ParticipationId = 1;
    private const int WeighedAthlete = 1;
    private const int WaitingAthlete = 2;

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
        await _dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedClub());
        await _dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedAthlete());
        await _dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedAgeCategories());
        await _dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedWeightCategories());
        await InsertWaitingAthleteAsync();
        await InsertMeetAsync();
        await InsertParticipationAsync();
        await InsertNominationAsync(WeighedAthlete, ParticipationId);
        await InsertNominationAsync(WaitingAthlete, participationId: null);

        await _dbContext.GetService<IMigrator>().MigrateAsync(TestedMigration);
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task GivesEveryStoredParticipationAndRegistrationALiftOff()
    {
        // Act
        List<bool> liftOffs = await _dbContext.Database
            .SqlQuery<bool>($"SELECT BenchLiftOff AS Value FROM dbo.Participations UNION ALL SELECT BenchLiftOff FROM dbo.Nominations")
            .ToListAsync(TestContext.Current.CancellationToken);

        // Assert
        liftOffs.ShouldBe([true, true, true]);
    }

    [Fact]
    public async Task Down_DropsTheColumns()
    {
        // Act
        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);

        // Assert
        int columns = await _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.columns WHERE object_id IN (OBJECT_ID('dbo.Nominations'), OBJECT_ID('dbo.Participations')) AND name = 'BenchLiftOff'")
            .SingleAsync(TestContext.Current.CancellationToken);
        columns.ShouldBe(0);
    }

    private async Task InsertWaitingAthleteAsync() =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Athletes ON;
            INSERT INTO Athletes (AthleteId, Firstname, Lastname, DateOfBirth, Gender, CountryCode, Slug)
            VALUES ({WaitingAthlete}, N'Prufa', N'Bíður', '1990-01-01', 'm', {TestSeedConstants.Country.Code}, 'prufa-bidur');
            SET IDENTITY_INSERT Athletes OFF;
            """);

    private async Task InsertMeetAsync() =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar, IsInternational, AgeGroups)
            VALUES ({MeetId}, N'Vigtunarmót', 'vigtunarmot', NULL, '2025-03-15', '2025-03-15', 1, 1, 1, 1, 1, 0, 0, 1, 1, 1, 0, 2);
            SET IDENTITY_INSERT Meets OFF;
            """);

    private async Task InsertParticipationAsync() =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Participations ON;
            INSERT INTO Participations (ParticipationId, AthleteId, MeetId, Weight, WeightCategoryId, AgeCategoryId, Place, Disqualified, Squat, Benchpress, Deadlift, Total, Wilks, IPFPoints, LotNo)
            VALUES ({ParticipationId}, {WeighedAthlete}, {MeetId}, 80.5, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 1);
            SET IDENTITY_INSERT Participations OFF;
            """);

    private async Task InsertNominationAsync(int athleteId, int? participationId) =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO Nominations (MeetId, AthleteId, AgeCategoryId, WeightCategoryId, RegisteredOn, RegisteredBy, RegisteredAfterDeadline, HasBoardExemption, ParticipationId)
            VALUES ({MeetId}, {athleteId}, 1, 1, '2025-02-01', 'seed', 0, 0, {participationId});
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
