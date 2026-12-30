using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.Tests.Shared;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class AddLiftingSessionsMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261229075746_DropEquipmentCheckTimes";
    private const string TestedMigration = "20261229203118_AddLiftingSessions";

    private const int TwoPlatforms = 301;
    private const int OnlyAStart = 302;
    private const int BothParts = 303;
    private const int OnlyTheSecondPart = 304;
    private const int NoTimes = 305;

    private static readonly DateOnly MeetDay = new(2027, 4, 24);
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

        foreach (int meetId in (int[])[TwoPlatforms, OnlyAStart, BothParts, OnlyTheSecondPart, NoTimes])
        {
            await InsertPublishedMeetAsync(meetId);
        }

        await InsertGroupAsync(TwoPlatforms, platform: 1, number: 1, dayPart: 0, startsAt: At(11, 0), weighInFrom: At(9, 0));
        await InsertGroupAsync(TwoPlatforms, platform: 2, number: 2, dayPart: 0, startsAt: At(10, 30), weighInFrom: At(8, 30));

        await InsertGroupAsync(OnlyAStart, platform: 1, number: 1, dayPart: 0, startsAt: At(12, 0), weighInFrom: null);
        await InsertGroupAsync(OnlyAStart, platform: 1, number: 2, dayPart: 0, startsAt: At(12, 45), weighInFrom: null);

        // The old numbers do not follow the parts of the day, and the first part has more groups than a session takes.
        await InsertGroupAsync(BothParts, platform: 1, number: 1, dayPart: 1, startsAt: At(16, 0), weighInFrom: At(14, 0).AddDays(1));
        await InsertGroupAsync(BothParts, platform: 1, number: 2, dayPart: 0, startsAt: At(11, 0), weighInFrom: At(9, 0));
        await InsertGroupAsync(BothParts, platform: 1, number: 3, dayPart: 0, startsAt: null, weighInFrom: null);
        await InsertGroupAsync(BothParts, platform: 1, number: 4, dayPart: 0, startsAt: null, weighInFrom: null);
        await InsertGroupAsync(BothParts, platform: 1, number: 5, dayPart: 0, startsAt: null, weighInFrom: null);

        await InsertGroupAsync(OnlyTheSecondPart, platform: 1, number: 1, dayPart: 1, startsAt: At(16, 0), weighInFrom: At(14, 0));
        await InsertGroupAsync(NoTimes, platform: 1, number: 1, dayPart: 0, startsAt: null, weighInFrom: null);

        await _dbContext.GetService<IMigrator>().MigrateAsync(TestedMigration);
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task GivesTwoPlatformsOneSession_WithTheEarliestWeighIn()
    {
        // Act
        List<GroupRow> groups = await GroupsAsync(TwoPlatforms);

        // Assert
        groups.ShouldBe([new GroupRow(1, 1, 1, MeetDay, new TimeOnly(8, 30)), new GroupRow(2, 2, 1, MeetDay, new TimeOnly(8, 30))]);
    }

    [Fact]
    public async Task StartsTheWeighInTwoHoursBeforeTheEarliestStart_WhenNoGroupHasAWeighIn()
    {
        // Act
        List<GroupRow> groups = await GroupsAsync(OnlyAStart);

        // Assert
        groups.ShouldAllBe(g => g.SessionNumber == 1 && g.Day == MeetDay && g.WeighInFrom == new TimeOnly(10, 0));
    }

    [Fact]
    public async Task GivesEachPartASession_AndNumbersTheGroupsBySession()
    {
        // Act
        List<GroupRow> groups = await GroupsAsync(BothParts);

        // Assert
        groups.Select(g => (g.OldNumber, g.Number, g.SessionNumber)).ShouldBe([(2, 1, 1), (3, 2, 1), (4, 3, 1), (5, 4, 1), (1, 5, 2)]);
        groups[0].WeighInFrom.ShouldBe(new TimeOnly(9, 0));
        groups[^1].ShouldBe(new GroupRow(1, 5, 2, MeetDay.AddDays(1), new TimeOnly(14, 0)));
    }

    [Fact]
    public async Task NumbersTheSessionFromOne_WhenOnlyTheSecondPartHasAGroup()
    {
        // Act
        List<GroupRow> groups = await GroupsAsync(OnlyTheSecondPart);

        // Assert
        groups.ShouldBe([new GroupRow(1, 1, 1, MeetDay, new TimeOnly(14, 0))]);
    }

    [Fact]
    public async Task PutsTheSessionOnTheMeetsFirstDayWithoutATime_WhenNoGroupHasOne()
    {
        // Act
        List<GroupRow> groups = await GroupsAsync(NoTimes);

        // Assert
        groups.ShouldBe([new GroupRow(1, 1, 1, MeetDay, null)]);
    }

    [Fact]
    public async Task KeepsTheMeetsScheduleStamps()
    {
        // Act
        List<ScheduleStampsRow> stamps = await _dbContext.Database
            .SqlQuery<ScheduleStampsRow>($"SELECT SchedulePublishedAt, ScheduleUpdatedAt FROM dbo.Meets")
            .ToListAsync(TestContext.Current.CancellationToken);

        // Assert
        stamps.Count.ShouldBe(5);
        stamps.ShouldAllBe(s => s == new ScheduleStampsRow(PublishedAt, UpdatedAt));
    }

    [Fact]
    public async Task Down_PutsTheSessionsAfterTheFirstInTheSecondPart_WithoutTimes()
    {
        // Act
        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);

        // Assert
        List<PartRow> groups = await _dbContext.Database
            .SqlQuery<PartRow>($"SELECT Number, DayPart, StartsAt, WeighInFrom, WeighInTo FROM dbo.LiftingGroups WHERE MeetId = {BothParts}")
            .OrderBy(g => g.Number)
            .ToListAsync(TestContext.Current.CancellationToken);
        groups.Select(g => g.DayPart).ShouldBe([0, 0, 0, 0, 1]);
        groups.ShouldAllBe(g => g.StartsAt == null && g.WeighInFrom == null && g.WeighInTo == null);
    }

    private static DateTime At(int hour, int minute) => MeetDay.ToDateTime(new TimeOnly(hour, minute));

    // The group's id carries its old number (see InsertGroupAsync).
    private Task<List<GroupRow>> GroupsAsync(int meetId) =>
        _dbContext.Database
            .SqlQuery<GroupRow>($"""
                SELECT g.LiftingGroupId - g.MeetId * 10 AS OldNumber, g.Number, s.Number AS SessionNumber, s.Day, s.WeighInFrom
                FROM dbo.LiftingGroups g
                JOIN dbo.LiftingSessions s ON s.LiftingSessionId = g.LiftingSessionId
                WHERE g.MeetId = {meetId}
                """)
            .OrderBy(g => g.Number)
            .ToListAsync(TestContext.Current.CancellationToken);

    private async Task InsertPublishedMeetAsync(int meetId)
    {
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar, IsInternational, AgeGroups, SchedulePublishedAt, ScheduleUpdatedAt)
            VALUES ({meetId}, CONCAT(N'Sýnimót ', {meetId}), CONCAT(N'synimot-', {meetId}), NULL, '2027-04-24', '2027-04-25', 1, 0, 1, 1, 1, 0, 0, 1, 1, 1, 0, 2, {PublishedAt}, {UpdatedAt});
            SET IDENTITY_INSERT Meets OFF;

            SET IDENTITY_INSERT Platforms ON;
            INSERT INTO Platforms (PlatformId, MeetId, Number, DisplayKey)
            VALUES ({(meetId * 10) + 1}, {meetId}, 1, CONCAT('migration-test-display-key-1-', {meetId})),
                   ({(meetId * 10) + 2}, {meetId}, 2, CONCAT('migration-test-display-key-2-', {meetId}));
            SET IDENTITY_INSERT Platforms OFF;
            """);
    }

    private async Task InsertGroupAsync(int meetId, int platform, int number, int dayPart, DateTime? startsAt, DateTime? weighInFrom)
    {
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT LiftingGroups ON;
            INSERT INTO LiftingGroups (LiftingGroupId, MeetId, PlatformId, Number, DayPart, StartsAt, WeighInFrom, WeighInTo)
            VALUES ({(meetId * 10) + number}, {meetId}, {(meetId * 10) + platform}, {number}, {dayPart}, {startsAt}, {weighInFrom}, NULL);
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

    private sealed record class GroupRow(int OldNumber, int Number, int SessionNumber, DateOnly Day, TimeOnly? WeighInFrom);

    private sealed record class PartRow(int Number, int DayPart, DateTime? StartsAt, DateTime? WeighInFrom, DateTime? WeighInTo);

    private sealed record class ScheduleStampsRow(DateTime? SchedulePublishedAt, DateTime? ScheduleUpdatedAt);
}
