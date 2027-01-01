using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.Tests.Shared;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests;

// On a database of its own, because the script under test empties every table it covers.
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class CleanupSqlTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const int PlatformId = 1;
    private const int SessionId = 1;
    private const int GroupId = 1;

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

        await _dbContext.Database.MigrateAsync();

        string[] seeds =
        [
            BaseSeedSql.SeedUsersAndRoles(),
            BaseSeedSql.SeedClub(),
            BaseSeedSql.SeedAthlete(),
            BaseSeedSql.SeedAgeCategories(),
            BaseSeedSql.SeedWeightCategories(),
            BaseSeedSql.SeedEras(),
            BaseSeedSql.SeedEraWeightCategories(),
            BaseSeedSql.SeedMeet(),
            BaseSeedSql.SeedBaseParticipations(),
            BaseSeedSql.SeedBaseAttempts(),
            BaseSeedSql.SeedBaseRecords(),
            BaseSeedSql.SetAthleteClubSql(),
        ];

        foreach (string seed in seeds)
        {
            await _dbContext.Database.ExecuteSqlRawAsync(seed);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task EmptiesTheTablesOfAMeetWithAPlatformSessionGroupAndNomination()
    {
        // Arrange
        await InsertPreparedMeetAsync();
        (await CountPreparedMeetRowsAsync()).ShouldAllBe(rows => rows > 0);

        // Act
        await _dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.CleanupSql(), TestContext.Current.CancellationToken);

        // Assert
        (await CountPreparedMeetRowsAsync()).ShouldAllBe(rows => rows == 0);
    }

    [Fact]
    public async Task EmptiesAthleteClaimsAndClubAdmins()
    {
        // Arrange
        await InsertAthleteClaimAndClubAdminAsync();
        (await CountClaimAndAdminRowsAsync()).ShouldAllBe(rows => rows > 0);

        // Act
        await _dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.CleanupSql(), TestContext.Current.CancellationToken);

        // Assert
        (await CountClaimAndAdminRowsAsync()).ShouldAllBe(rows => rows == 0);
    }

    private async Task InsertPreparedMeetAsync() =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Platforms ON;
            INSERT INTO Platforms (PlatformId, MeetId, Number, DisplayKey)
            VALUES ({PlatformId}, {TestSeedConstants.Meet.Id}, 1, 'cleanup-test-display-key');
            SET IDENTITY_INSERT Platforms OFF;

            SET IDENTITY_INSERT LiftingSessions ON;
            INSERT INTO LiftingSessions (LiftingSessionId, MeetId, Number, Day)
            VALUES ({SessionId}, {TestSeedConstants.Meet.Id}, 1, '2025-03-15');
            SET IDENTITY_INSERT LiftingSessions OFF;

            SET IDENTITY_INSERT LiftingGroups ON;
            INSERT INTO LiftingGroups (LiftingGroupId, MeetId, PlatformId, LiftingSessionId, Number)
            VALUES ({GroupId}, {TestSeedConstants.Meet.Id}, {PlatformId}, {SessionId}, 1);
            SET IDENTITY_INSERT LiftingGroups OFF;

            UPDATE Participations SET LiftingGroupId = {GroupId} WHERE ParticipationId = 1;

            INSERT INTO Nominations (MeetId, AthleteId, AgeCategoryId, WeightCategoryId, RegisteredOn, RegisteredBy, RegisteredAfterDeadline, HasBoardExemption, ParticipationId, LiftingGroupId)
            VALUES ({TestSeedConstants.Meet.Id}, {TestSeedConstants.Athlete.Id}, 1, 1, '2025-02-01', 'seed', 0, 0, 1, {GroupId});

            INSERT INTO PlatformActions (PlatformId, Kind, ParticipationId, DisciplineId, Round, CreatedBy, CreatedAt)
            VALUES ({PlatformId}, 'BarReady', 1, 1, 1, 'seed', '2025-03-15T11:00:00');
            """,
            TestContext.Current.CancellationToken);

    private async Task InsertAthleteClaimAndClubAdminAsync() =>
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO AthleteClaims (UserId, AthleteId, Username, Status, RequestedOn, RequestedBy)
            VALUES ({TestSeedConstants.User.Id}, {TestSeedConstants.Athlete.Id}, {TestSeedConstants.User.Username}, 'Waiting', '2025-02-01', 'seed');

            INSERT INTO ClubAdmins (UserId, ClubId, Username, AppointedOn, AppointedBy)
            VALUES ({TestSeedConstants.User.Id}, {TestSeedConstants.Club.Id}, {TestSeedConstants.User.Username}, '2025-02-01', 'seed');
            """,
            TestContext.Current.CancellationToken);

    private async Task<List<int>> CountPreparedMeetRowsAsync() =>
        await _dbContext.Database
            .SqlQuery<int>(
                $"""
                SELECT COUNT(*) AS Value FROM Nominations
                UNION ALL SELECT COUNT(*) FROM LiftingGroups
                UNION ALL SELECT COUNT(*) FROM Platforms
                UNION ALL SELECT COUNT(*) FROM LiftingSessions
                UNION ALL SELECT COUNT(*) FROM PlatformActions
                """)
            .ToListAsync(TestContext.Current.CancellationToken);

    private async Task<List<int>> CountClaimAndAdminRowsAsync() =>
        await _dbContext.Database
            .SqlQuery<int>(
                $"""
                SELECT COUNT(*) AS Value FROM AthleteClaims
                UNION ALL SELECT COUNT(*) FROM ClubAdmins
                """)
            .ToListAsync(TestContext.Current.CancellationToken);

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
