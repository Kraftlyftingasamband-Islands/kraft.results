using System.Diagnostics.CodeAnalysis;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class MarkReykjavikInternationalGamesInternationalMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261222150000_ClearTeamSettingsOnInternationalAndManualPlacesMeets";

    private const int Rig2016MeetId = 101;
    private const int Rig2017MeetId = 102;
    private const int Rig2023MeetId = 103;
    private const int Rig2024MeetId = 104;
    private const int Rig2012MeetId = 105;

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

        await InsertMeetAsync(Rig2016MeetId, "RIG");
        await InsertMeetAsync(Rig2017MeetId, "rig-2017");
        await InsertMeetAsync(Rig2023MeetId, "rig-2023");
        await InsertMeetAsync(Rig2024MeetId, "reykjavik-international-games-2024");
        await InsertMeetAsync(Rig2012MeetId, "rig-2012");

        await _dbContext.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Theory]
    [InlineData(Rig2016MeetId)]
    [InlineData(Rig2017MeetId)]
    [InlineData(Rig2023MeetId)]
    [InlineData(Rig2024MeetId)]
    public async Task MarksMeetInternational_AndSwitchesTeamSettingsOff(int meetId)
    {
        // Act
        MeetSettings settings = await GetMeetSettingsAsync(meetId);

        // Assert
        settings.ShouldBe(new MeetSettings(IsInternational: true, IsInTeamCompetition: false, ShowTeamPoints: false));
    }

    [Fact]
    public async Task LeavesOtherMeetsDomestic()
    {
        // Act
        MeetSettings settings = await GetMeetSettingsAsync(Rig2012MeetId);

        // Assert
        settings.ShouldBe(new MeetSettings(IsInternational: false, IsInTeamCompetition: true, ShowTeamPoints: true));
    }

    private async Task<MeetSettings> GetMeetSettingsAsync(int meetId) =>
        await _dbContext.Database
            .SqlQuery<MeetSettings>($"SELECT IsInternational, IsInTeamCompetition, ShowTeamPoints FROM dbo.Meets WHERE MeetId = {meetId}")
            .SingleAsync(TestContext.Current.CancellationToken);

    private async Task InsertMeetAsync(int meetId, string slug)
    {
        string title = $"Meet {meetId}";

        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowWilks, ShowTeamPoints, ShowBodyWeight, ShowTeams, RecordsPossible, PublishedInCalendar, IsInternational)
            VALUES ({meetId}, {title}, {slug}, NULL, '2025-03-15', '2025-03-15', 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 1, 1, 0);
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

    private sealed record MeetSettings(bool IsInternational, bool IsInTeamCompetition, bool ShowTeamPoints);
}
