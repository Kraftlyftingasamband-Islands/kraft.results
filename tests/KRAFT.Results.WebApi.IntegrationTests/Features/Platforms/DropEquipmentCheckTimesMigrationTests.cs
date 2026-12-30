using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.Tests.Shared;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class DropEquipmentCheckTimesMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261228215751_RequireMeetAgeGroups";
    private const string TestedMigration = "20261229075746_DropEquipmentCheckTimes";

    private const int MeetId = 301;
    private const int PlatformId = 311;
    private const int GroupId = 321;

    private static readonly DateTime GroupStart = new(2027, 4, 24, 11, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime GroupWeighInFrom = new(2027, 4, 24, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime GroupWeighInTo = new(2027, 4, 24, 10, 30, 0, DateTimeKind.Utc);
    private static readonly DateTime PublishedAt = new(2027, 4, 19, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime UpdatedAt = new(2027, 4, 20, 14, 5, 0, DateTimeKind.Utc);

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
        await InsertPublishedMeetWithATimedGroupAsync();

        await _dbContext.GetService<IMigrator>().MigrateAsync(TestedMigration);
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task KeepsTheGroupsStartAndWeighIn()
    {
        // Act
        GroupTimesRow times = await _dbContext.Database
            .SqlQuery<GroupTimesRow>($"SELECT StartsAt, WeighInFrom, WeighInTo FROM dbo.LiftingGroups WHERE LiftingGroupId = {GroupId}")
            .SingleAsync(TestContext.Current.CancellationToken);

        // Assert
        times.ShouldBe(new GroupTimesRow(GroupStart, GroupWeighInFrom, GroupWeighInTo));
    }

    [Fact]
    public async Task KeepsTheMeetsScheduleStamps()
    {
        // Act
        ScheduleStampsRow stamps = await _dbContext.Database
            .SqlQuery<ScheduleStampsRow>($"SELECT SchedulePublishedAt, ScheduleUpdatedAt FROM dbo.Meets WHERE MeetId = {MeetId}")
            .SingleAsync(TestContext.Current.CancellationToken);

        // Assert
        stamps.ShouldBe(new ScheduleStampsRow(PublishedAt, UpdatedAt));
    }

    [Fact]
    public async Task DropsTheEquipmentCheckColumns()
    {
        // Act
        List<string> columns = await _dbContext.Database
            .SqlQuery<string>($"SELECT name AS Value FROM sys.columns WHERE object_id = OBJECT_ID('dbo.LiftingGroups')")
            .ToListAsync(TestContext.Current.CancellationToken);

        // Assert
        columns.ShouldNotContain("EquipmentCheckFrom");
        columns.ShouldNotContain("EquipmentCheckTo");
    }

    private async Task InsertPublishedMeetWithATimedGroupAsync()
    {
        DateTime checkFrom = GroupWeighInFrom.AddMinutes(15);
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar, IsInternational, AgeGroups, SchedulePublishedAt, ScheduleUpdatedAt)
            VALUES ({MeetId}, N'Sýnimót', N'synimot', NULL, '2027-04-24', '2027-04-24', 1, 0, 1, 1, 1, 0, 0, 1, 1, 1, 0, 2, {PublishedAt}, {UpdatedAt});
            SET IDENTITY_INSERT Meets OFF;

            SET IDENTITY_INSERT Platforms ON;
            INSERT INTO Platforms (PlatformId, MeetId, Number, DisplayKey)
            VALUES ({PlatformId}, {MeetId}, 1, 'migration-test-display-key-0000000000000000');
            SET IDENTITY_INSERT Platforms OFF;

            SET IDENTITY_INSERT LiftingGroups ON;
            INSERT INTO LiftingGroups (LiftingGroupId, MeetId, PlatformId, Number, DayPart, StartsAt, WeighInFrom, WeighInTo, EquipmentCheckFrom, EquipmentCheckTo)
            VALUES ({GroupId}, {MeetId}, {PlatformId}, 1, 0, {GroupStart}, {GroupWeighInFrom}, {GroupWeighInTo}, {checkFrom}, {GroupWeighInTo});
            SET IDENTITY_INSERT LiftingGroups OFF;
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

    private sealed record class GroupTimesRow(DateTime? StartsAt, DateTime? WeighInFrom, DateTime? WeighInTo);

    private sealed record class ScheduleStampsRow(DateTime? SchedulePublishedAt, DateTime? ScheduleUpdatedAt);
}
