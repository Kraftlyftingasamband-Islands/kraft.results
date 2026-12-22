using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.Tests.Shared;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class MakeMeetSlugUniqueMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20260809112809_RenameTeamToClub";
    private const int MaxSlugLength = 100;

    private static readonly string LongBase = new string('x', MaxSlugLength - 3) + "-zz";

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

        await InsertMeetAsync(101, "dup-a", participations: 0);
        await InsertMeetAsync(102, "dup-a", participations: 2);
        await InsertMeetAsync(103, "dup-a", participations: 1);
        await InsertMeetAsync(104, "dup-a-2", participations: 0);
        await InsertMeetAsync(201, "dup-b", participations: 0);
        await InsertMeetAsync(202, "dup-b", participations: 0);
        await InsertMeetAsync(301, LongBase, participations: 0);
        await InsertMeetAsync(302, LongBase, participations: 0);
        await InsertMeetAsync(401, "solo", participations: 0);

        await _dbContext.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task MeetWithMostParticipationsKeepsSlug()
    {
        // Act
        string slug = await GetSlugAsync(102);

        // Assert
        slug.ShouldBe("dup-a");
    }

    [Fact]
    public async Task OtherMeetsTakeFirstFreeSuffix_InOrderOfParticipations_SkippingTakenSuffixes()
    {
        // Act
        string mostParticipations = await GetSlugAsync(103);
        string fewestParticipations = await GetSlugAsync(101);
        string alreadySuffixed = await GetSlugAsync(104);

        // Assert
        mostParticipations.ShouldBe("dup-a-3");
        fewestParticipations.ShouldBe("dup-a-4");
        alreadySuffixed.ShouldBe("dup-a-2");
    }

    [Fact]
    public async Task LowestMeetIdKeepsSlug_WhenNoMeetHasParticipations()
    {
        // Act
        string lowest = await GetSlugAsync(201);
        string other = await GetSlugAsync(202);

        // Assert
        lowest.ShouldBe("dup-b");
        other.ShouldBe("dup-b-2");
    }

    [Fact]
    public async Task ShortensBaseAndTrimsTrailingHyphen_WhenSuffixedSlugWouldExceedMaxLength()
    {
        // Act
        string kept = await GetSlugAsync(301);
        string renamed = await GetSlugAsync(302);

        // Assert
        kept.ShouldBe(LongBase);
        renamed.ShouldBe(new string('x', MaxSlugLength - 3) + "-2");
    }

    [Fact]
    public async Task LeavesUniqueSlugUnchanged()
    {
        // Act
        string slug = await GetSlugAsync(401);

        // Assert
        slug.ShouldBe("solo");
    }

    [Fact]
    public async Task MakesSlugIndexUnique()
    {
        // Act
        bool isUnique = await _dbContext.Database
            .SqlQuery<bool>($"SELECT is_unique AS Value FROM sys.indexes WHERE name = 'IX_Meets_Slug_Unique' AND object_id = OBJECT_ID('dbo.Meets')")
            .SingleAsync(TestContext.Current.CancellationToken);

        // Assert
        isUnique.ShouldBeTrue();
    }

    private async Task InsertMeetAsync(int meetId, string slug, int participations)
    {
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowWilks, ShowTeamPoints, ShowBodyWeight, ShowTeams, RecordsPossible, PublishedInCalendar)
            VALUES ({meetId}, {slug}, {slug}, '2025-03-15', '2025-03-15', 1, 1, 1, 1, 1, 0, 1, 0, 1, 0, 1, 1);
            SET IDENTITY_INSERT Meets OFF;
            """);

        for (int i = 0; i < participations; i++)
        {
            await _dbContext.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO Participations (AthleteId, MeetId, Weight, WeightCategoryId, AgeCategoryId, Place, Disqualified, Squat, Benchpress, Deadlift, Total, Wilks, IPFPoints, LotNo)
                VALUES (1, {meetId}, 80.5, 1, 1, 1, 0, 200.0, 130.0, 250.0, 580.0, 400.0, 85.5, 1);
                """);
        }
    }

    private Task<string> GetSlugAsync(int meetId) =>
        _dbContext.Database
            .SqlQuery<string>($"SELECT Slug AS Value FROM dbo.Meets WHERE MeetId = {meetId}")
            .SingleAsync(TestContext.Current.CancellationToken);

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
