using System.Diagnostics.CodeAnalysis;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class RemoveMeetShowWilksMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261222192254_RemoveMeetShowTeams";

    private const int ShowWilksOnMeetId = 101;
    private const int ShowWilksOffMeetId = 102;
    private const int MeetAddedAfterRollbackId = 103;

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

        await InsertMeetWithShowWilksAsync(ShowWilksOnMeetId, showWilks: true);
        await InsertMeetWithShowWilksAsync(ShowWilksOffMeetId, showWilks: false);

        await _dbContext.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task DropsShowWilksColumn()
    {
        // Act
        int columns = await _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Meets') AND name = 'ShowWilks'")
            .SingleAsync(TestContext.Current.CancellationToken);

        // Assert
        columns.ShouldBe(0);
    }

    [Fact]
    public async Task DropsShowWilksDefaultConstraint()
    {
        // Act
        int constraints = await _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.default_constraints WHERE name = 'DF_Meets_ShowWilks'")
            .SingleAsync(TestContext.Current.CancellationToken);

        // Assert
        constraints.ShouldBe(0);
    }

    [Fact]
    public async Task KeepsMeets_WhenColumnIsDropped()
    {
        // Act
        List<int> meetIds = await _dbContext.Database
            .SqlQuery<int>($"SELECT MeetId AS Value FROM dbo.Meets WHERE MeetId IN ({ShowWilksOnMeetId}, {ShowWilksOffMeetId}) ORDER BY MeetId")
            .ToListAsync(TestContext.Current.CancellationToken);

        // Assert
        meetIds.ShouldBe([ShowWilksOnMeetId, ShowWilksOffMeetId]);
    }

    [Fact]
    public async Task RestoresShowWilksAsTrueByDefault_WhenRolledBack()
    {
        // Arrange
        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);

        // Act
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar, IsInternational)
            VALUES ({MeetAddedAfterRollbackId}, 'Meet 103', 'meet-103', NULL, '2025-03-15', '2025-03-15', 1, 1, 1, 1, 1, 0, 0, 1, 1, 1, 0);
            SET IDENTITY_INSERT Meets OFF;
            """,
            TestContext.Current.CancellationToken);

        // Assert
        List<bool> showWilks = await _dbContext.Database
            .SqlQuery<bool>($"SELECT ShowWilks AS Value FROM dbo.Meets WHERE MeetId IN ({ShowWilksOffMeetId}, {MeetAddedAfterRollbackId})")
            .ToListAsync(TestContext.Current.CancellationToken);
        showWilks.ShouldBe([true, true]);
    }

    private async Task InsertMeetWithShowWilksAsync(int meetId, bool showWilks)
    {
        string title = $"Meet {meetId}";
        string slug = $"meet-{meetId}";

        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowWilks, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar, IsInternational)
            VALUES ({meetId}, {title}, {slug}, NULL, '2025-03-15', '2025-03-15', 1, 1, 1, 1, 1, 0, {showWilks}, 0, 1, 1, 1, 0);
            SET IDENTITY_INSERT Meets OFF;
            """);
    }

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
