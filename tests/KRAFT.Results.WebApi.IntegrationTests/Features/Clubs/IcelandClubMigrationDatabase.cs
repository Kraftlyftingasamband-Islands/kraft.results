using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.ClubHistory;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Clubs;

// A database migrated to the migration before MoveResultsOffIcelandClub, seeded with raw SQL, then migrated to the latest.
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
internal sealed class IcelandClubMigrationDatabase(SqlServerFixture sqlServer) : IAsyncDisposable
{
    private const string PreviousMigration = "20261223231907_RemoveEditorRole";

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

    internal Task MigrateToLatestAsync() => _dbContext.Database.MigrateAsync();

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

    internal Task InsertAthleteAsync(int athleteId)
    {
        string slug = $"athlete-{athleteId}";

        return _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Athletes ON;
            INSERT INTO Athletes (AthleteId, Firstname, Lastname, Gender, CountryCode, Slug)
            VALUES ({athleteId}, 'Athlete', {slug}, 'm', 'ISL', {slug});
            SET IDENTITY_INSERT Athletes OFF;
            """);
    }

    internal Task InsertHistoryEntryAsync(int athleteId, int clubId, DateOnly startDate, bool isEstimated = false, bool hasBoardExemption = false) =>
        _dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO ClubHistory (AthleteId, ClubId, StartDate, IsEstimated, HasBoardExemption)
            VALUES ({athleteId}, {clubId}, {startDate}, {isEstimated}, {hasBoardExemption});
            """);

    internal async Task InsertResultAsync(int participationId, int athleteId, int? clubId, DateOnly meetDate, bool isInternational)
    {
        int meetId = participationId;
        string meetSlug = $"meet-{meetId}";
        DateTime startDate = meetDate.ToDateTime(new TimeOnly(10, 0));

        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar, IsInternational)
            VALUES ({meetId}, {meetSlug}, {meetSlug}, {startDate}, {startDate}, 1, 1, 1, 1, 1, 0, 0, 1, 1, 1, {isInternational});
            SET IDENTITY_INSERT Meets OFF;

            SET IDENTITY_INSERT Participations ON;
            INSERT INTO Participations (ParticipationId, AthleteId, MeetId, Weight, WeightCategoryId, AgeCategoryId, Place, Disqualified, Squat, Benchpress, Deadlift, Total, Wilks, IPFPoints, LotNo, TeamId)
            VALUES ({participationId}, {athleteId}, {meetId}, 80.5, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 1, {clubId});
            SET IDENTITY_INSERT Participations OFF;

            INSERT INTO Attempts (ParticipationId, DisciplineId, Round, Weight, Good)
            VALUES ({participationId}, 0, 1, 100, 1);
            """);
    }

    internal async Task<int?> GetParticipationClubAsync(int participationId)
    {
        string club = await _dbContext.Database
            .SqlQuery<string>($"SELECT CONCAT(TeamId, '') AS Value FROM dbo.Participations WHERE ParticipationId = {participationId}")
            .SingleAsync(TestContext.Current.CancellationToken);

        return club.Length == 0 ? null : int.Parse(club, CultureInfo.InvariantCulture);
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

    internal Task<int> CountClubsWithSlugAsync(string slug) =>
        _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM dbo.Teams WHERE Slug = {slug}")
            .SingleAsync(TestContext.Current.CancellationToken);

    internal Task<int> CountRowsReferringToClubAsync(int clubId) =>
        _dbContext.Database
            .SqlQuery<int>(
                $"""
                SELECT (SELECT COUNT(*) FROM dbo.Participations WHERE TeamId = {clubId})
                     + (SELECT COUNT(*) FROM dbo.ClubHistory WHERE ClubId = {clubId}) AS Value
                """)
            .SingleAsync(TestContext.Current.CancellationToken);

    internal Task<string> GetParticipationAndAttemptCountsAsync() =>
        _dbContext.Database
            .SqlQuery<string>($"SELECT CONCAT((SELECT COUNT(*) FROM dbo.Participations), '|', (SELECT COUNT(*) FROM dbo.Attempts)) AS Value")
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
