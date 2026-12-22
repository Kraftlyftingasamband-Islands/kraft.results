using System.Diagnostics.CodeAnalysis;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class ClearTeamSettingsOnInternationalAndManualPlacesMeetsMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261222022055_AddMeetIsInternational";

    private const int InternationalMeetId = 101;
    private const int ManualPlacesMeetId = 102;
    private const int DomesticMeetId = 103;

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

        await InsertMeetAsync(InternationalMeetId, isInternational: true, calcPlaces: true);
        await InsertMeetAsync(ManualPlacesMeetId, isInternational: false, calcPlaces: false);
        await InsertMeetAsync(DomesticMeetId, isInternational: false, calcPlaces: true);

        await _dbContext.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task ClearsTeamSettings_WhenMeetIsInternational()
    {
        // Act
        TeamSettings settings = await GetTeamSettingsAsync(InternationalMeetId);

        // Assert
        settings.ShouldBe(new TeamSettings(false, false, true));
    }

    [Fact]
    public async Task ClearsTeamSettings_WhenMeetHasNoAutomaticPlaces()
    {
        // Act
        TeamSettings settings = await GetTeamSettingsAsync(ManualPlacesMeetId);

        // Assert
        settings.ShouldBe(new TeamSettings(false, false, false));
    }

    [Fact]
    public async Task KeepsTeamSettings_WhenMeetIsDomesticWithAutomaticPlaces()
    {
        // Act
        TeamSettings settings = await GetTeamSettingsAsync(DomesticMeetId);

        // Assert
        settings.ShouldBe(new TeamSettings(true, true, true));
    }

    private async Task<TeamSettings> GetTeamSettingsAsync(int meetId) =>
        await _dbContext.Database
            .SqlQuery<TeamSettings>($"SELECT IsInTeamCompetition, ShowTeamPoints, CalcPlaces FROM dbo.Meets WHERE MeetId = {meetId}")
            .SingleAsync(TestContext.Current.CancellationToken);

    private async Task InsertMeetAsync(int meetId, bool isInternational, bool calcPlaces)
    {
        string title = $"Meet {meetId}";
        string slug = $"meet-{meetId}";

        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowWilks, ShowTeamPoints, ShowBodyWeight, ShowTeams, RecordsPossible, PublishedInCalendar, IsInternational)
            VALUES ({meetId}, {title}, {slug}, NULL, '2025-03-15', '2025-03-15', {calcPlaces}, 1, 1, 1, 1, 1, 1, 1, 1, 0, 1, 1, {isInternational});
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

    private sealed record TeamSettings(bool IsInTeamCompetition, bool ShowTeamPoints, bool CalcPlaces);
}
