using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using KRAFT.Results.Tests.Shared;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.ClubHistory;

// A database migrated to the migration before AddClubHistory, seeded with raw SQL, then migrated to AddClubHistory.
// Later migrations rewrite the history and the result clubs it seeds.
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
internal sealed class ClubHistoryMigrationDatabase(SqlServerFixture sqlServer) : IAsyncDisposable
{
    private const string PreviousMigration = "20261223133439_ParticipationClubNoCascadeDelete";
    private const string AddClubHistoryMigration = "20261223153311_AddClubHistory";

    private readonly string _databaseName = $"kraft_test_{Guid.NewGuid():N}";
    private ResultsDbContext _dbContext = null!;

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    internal async Task CreateAtPreviousMigrationAsync()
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

        await _dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedAgeCategories());
        await _dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedWeightCategories());
    }

    internal Task MigrateToAddClubHistoryAsync() => _dbContext.GetService<IMigrator>().MigrateAsync(AddClubHistoryMigration);

    internal Task InsertClubAsync(int clubId, string slug)
    {
        string titleShort = $"C{clubId:00}";

        return _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Teams ON;
            INSERT INTO Teams (TeamId, Title, TitleShort, TitleFull, CountryCode, Slug)
            VALUES ({clubId}, {slug}, {titleShort}, {slug}, 'ISL', {slug});
            SET IDENTITY_INSERT Teams OFF;
            """);
    }

    internal Task InsertAthleteAsync(int athleteId, int? storedClubId, DateTime createdOn, DateTime modifiedOn)
    {
        string slug = $"athlete-{athleteId}";

        return _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Athletes ON;
            INSERT INTO Athletes (AthleteId, Firstname, Lastname, Gender, CountryCode, Slug, TeamId, CreatedOn, ModifiedOn)
            VALUES ({athleteId}, 'Athlete', {slug}, 'm', 'ISL', {slug}, {storedClubId}, {createdOn}, {modifiedOn});
            SET IDENTITY_INSERT Athletes OFF;
            """);
    }

    internal async Task InsertResultAsync(int participationId, int athleteId, int? clubId, DateOnly meetDate)
    {
        int meetId = participationId;
        string meetSlug = $"meet-{meetId}";
        DateTime startDate = meetDate.ToDateTime(new TimeOnly(10, 0));

        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar)
            VALUES ({meetId}, {meetSlug}, {meetSlug}, {startDate}, {startDate}, 1, 1, 1, 1, 1, 0, 0, 1, 1, 1);
            SET IDENTITY_INSERT Meets OFF;

            SET IDENTITY_INSERT Participations ON;
            INSERT INTO Participations (ParticipationId, AthleteId, MeetId, Weight, WeightCategoryId, AgeCategoryId, Place, Disqualified, Squat, Benchpress, Deadlift, Total, Wilks, IPFPoints, LotNo, TeamId)
            VALUES ({participationId}, {athleteId}, {meetId}, 80.5, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 1, {clubId});
            SET IDENTITY_INSERT Participations OFF;
            """);
    }

    internal async Task<List<ClubHistoryMigrationEntry>> GetHistoryAsync(int athleteId)
    {
        List<string> rows = await _dbContext.Database
            .SqlQuery<string>(
                $"""
                SELECT CONCAT(ClubId, '|', CONVERT(char(10), StartDate, 23), '|', CAST(IsEstimated AS int), '|', CAST(HasBoardExemption AS int)) AS Value
                FROM dbo.ClubHistory
                WHERE AthleteId = {athleteId}
                """)
            .ToListAsync(TestContext.Current.CancellationToken);

        return rows
            .Select(row => row.Split('|'))
            .Select(parts => new ClubHistoryMigrationEntry(
                int.Parse(parts[0], CultureInfo.InvariantCulture),
                DateOnly.ParseExact(parts[1], "yyyy-MM-dd", CultureInfo.InvariantCulture),
                parts[2] == "1",
                parts[3] == "1"))
            .OrderBy(e => e.StartDate)
            .ToList();
    }

    internal Task<List<string>> GetParticipationClubsAsync() =>
        _dbContext.Database
            .SqlQuery<string>($"SELECT CONCAT(ParticipationId, '|', TeamId) AS Value FROM dbo.Participations")
            .ToListAsync(TestContext.Current.CancellationToken);

    internal Task<int> CountAthleteColumnsNamedAsync(string columnName) =>
        _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Athletes') AND name = {columnName}")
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
