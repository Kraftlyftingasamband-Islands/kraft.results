using System.Diagnostics.CodeAnalysis;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class RemoveMeetShowTeamsMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261222160000_MarkReykjavikInternationalGamesInternational";

    private const int ShowTeamsOnMeetId = 101;
    private const int ShowTeamsOffMeetId = 102;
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

        // A database restored from the old system may carry a default constraint on the column under its own name.
        await _dbContext.Database.ExecuteSqlRawAsync("ALTER TABLE dbo.Meets ADD CONSTRAINT DF_Meets_ShowTeams_Legacy DEFAULT (0) FOR ShowTeams");

        await InsertMeetWithShowTeamsAsync(ShowTeamsOnMeetId, showTeams: true);
        await InsertMeetWithShowTeamsAsync(ShowTeamsOffMeetId, showTeams: false);

        await _dbContext.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task DropsShowTeamsColumn_WhenItHasADefaultConstraint()
    {
        // Act
        int columns = await CountShowTeamsColumnsAsync();

        // Assert
        columns.ShouldBe(0);
    }

    [Fact]
    public async Task KeepsMeets_WhenColumnIsDropped()
    {
        // Act
        List<int> meetIds = await _dbContext.Database
            .SqlQuery<int>($"SELECT MeetId AS Value FROM dbo.Meets WHERE MeetId IN ({ShowTeamsOnMeetId}, {ShowTeamsOffMeetId}) ORDER BY MeetId")
            .ToListAsync(TestContext.Current.CancellationToken);

        // Assert
        meetIds.ShouldBe([ShowTeamsOnMeetId, ShowTeamsOffMeetId]);
    }

    [Fact]
    public async Task RestoresShowTeamsAsFalseByDefault_WhenRolledBack()
    {
        // Arrange
        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);

        // Act
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowWilks, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar, IsInternational)
            VALUES ({MeetAddedAfterRollbackId}, 'Meet 103', 'meet-103', NULL, '2025-03-15', '2025-03-15', 1, 1, 1, 1, 1, 0, 1, 0, 1, 1, 1, 0);
            SET IDENTITY_INSERT Meets OFF;
            """,
            TestContext.Current.CancellationToken);

        // Assert
        List<bool> showTeams = await _dbContext.Database
            .SqlQuery<bool>($"SELECT ShowTeams AS Value FROM dbo.Meets WHERE MeetId IN ({ShowTeamsOnMeetId}, {MeetAddedAfterRollbackId})")
            .ToListAsync(TestContext.Current.CancellationToken);
        showTeams.ShouldBe([false, false]);
    }

    private async Task<int> CountShowTeamsColumnsAsync() =>
        await _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Meets') AND name = 'ShowTeams'")
            .SingleAsync(TestContext.Current.CancellationToken);

    private async Task InsertMeetWithShowTeamsAsync(int meetId, bool showTeams)
    {
        string title = $"Meet {meetId}";
        string slug = $"meet-{meetId}";

        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowWilks, ShowTeamPoints, ShowBodyWeight, ShowTeams, RecordsPossible, PublishedInCalendar, IsInternational)
            VALUES ({meetId}, {title}, {slug}, NULL, '2025-03-15', '2025-03-15', 1, 1, 1, 1, 1, 0, 1, 0, 1, {showTeams}, 1, 1, 0);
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
