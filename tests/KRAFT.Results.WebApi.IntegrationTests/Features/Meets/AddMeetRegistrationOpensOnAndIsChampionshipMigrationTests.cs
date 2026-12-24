using System.Diagnostics.CodeAnalysis;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class AddMeetRegistrationOpensOnAndIsChampionshipMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261223231907_RemoveEditorRole";

    private const int LowerCaseChampionshipMeetId = 101;
    private const int CupMeetId = 102;
    private const int CupChampionshipMeetId = 103;
    private const int InternationalChampionshipMeetId = 104;
    private const int AnnualMeetingId = 105;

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

        await InsertMeetAsync(LowerCaseChampionshipMeetId, "íslandsmeistaramót í réttstöðulyftu", isInternational: false);
        await InsertMeetAsync(CupMeetId, "Bikarmót í klassískri bekkpressu", isInternational: false);
        await InsertMeetAsync(CupChampionshipMeetId, "BIKARMEISTARAMÓT Í KRAFTLYFTINGUM", isInternational: false);
        await InsertMeetAsync(InternationalChampionshipMeetId, "Íslandsmeistaramót í kraftlyftingum", isInternational: true);
        await InsertMeetAsync(AnnualMeetingId, "Ársþing", isInternational: false);

        await _dbContext.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Theory]
    [InlineData(LowerCaseChampionshipMeetId)]
    [InlineData(CupMeetId)]
    [InlineData(CupChampionshipMeetId)]
    public async Task MarksDomesticMeetChampionship_WhenTitleStartsWithChampionshipName(int meetId)
    {
        // Act
        MeetRegistrationSettings settings = await GetSettingsAsync(meetId);

        // Assert
        settings.IsChampionship.ShouldBeTrue();
    }

    [Theory]
    [InlineData(InternationalChampionshipMeetId)]
    [InlineData(AnnualMeetingId)]
    public async Task LeavesMeetNotChampionship_WhenInternationalOrTitleDiffers(int meetId)
    {
        // Act
        MeetRegistrationSettings settings = await GetSettingsAsync(meetId);

        // Assert
        settings.IsChampionship.ShouldBeFalse();
    }

    [Fact]
    public async Task LeavesEveryRegistrationOpeningDateEmpty()
    {
        // Act
        int openingDates = await _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM dbo.Meets WHERE RegistrationOpensOn IS NOT NULL")
            .SingleAsync(TestContext.Current.CancellationToken);

        // Assert
        openingDates.ShouldBe(0);
    }

    private async Task<MeetRegistrationSettings> GetSettingsAsync(int meetId) =>
        await _dbContext.Database
            .SqlQuery<MeetRegistrationSettings>($"SELECT IsChampionship, RegistrationOpensOn FROM dbo.Meets WHERE MeetId = {meetId}")
            .SingleAsync(TestContext.Current.CancellationToken);

    private async Task InsertMeetAsync(int meetId, string title, bool isInternational)
    {
        string slug = $"meet-{meetId}";

        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar, IsInternational)
            VALUES ({meetId}, {title}, {slug}, NULL, '2025-03-15', '2025-03-15', 1, 1, 1, 1, 1, 0, 0, 1, 1, 1, {isInternational});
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

    private sealed record MeetRegistrationSettings(bool IsChampionship, DateOnly? RegistrationOpensOn);
}
