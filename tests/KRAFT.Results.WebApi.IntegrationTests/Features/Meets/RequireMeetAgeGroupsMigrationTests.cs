using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Tests.Shared;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class RequireMeetAgeGroupsMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261228141729_AddPlatformDisplayKeys";

    private const int OpenCategory = 1;
    private const int JuniorCategory = 2;
    private const int Masters1Category = 4;

    private const int TitleOnlyMeet = 201;
    private const int LiftersOnlyMeet = 202;
    private const int TitleAndLiftersMeet = 203;
    private const int NeitherMeet = 204;
    private const int StoredGroupsMeet = 205;

    private readonly string _databaseName = $"kraft_test_{Guid.NewGuid():N}";
    private ResultsDbContext _dbContext = null!;
    private int _nextParticipationId = 1;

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
        await InsertAthletesAsync(2, 3, 4, 5);

        await InsertMeetAsync(TitleOnlyMeet, "Íslandsmeistaramót unglinga", MeetAgeGroups.None);

        await InsertMeetAsync(LiftersOnlyMeet, "Bikarmót í klassískum kraftlyftingum", MeetAgeGroups.None);
        int masters = await InsertParticipationAsync(LiftersOnlyMeet, athleteId: 2, Masters1Category);
        await InsertNominationAsync(LiftersOnlyMeet, athleteId: 2, JuniorCategory, participationId: masters);
        await InsertNominationAsync(LiftersOnlyMeet, athleteId: 3, OpenCategory);
        await InsertNominationAsync(LiftersOnlyMeet, athleteId: 4, JuniorCategory, waiting: true);
        await InsertNominationAsync(LiftersOnlyMeet, athleteId: 5, JuniorCategory, withdrawn: true);

        await InsertMeetAsync(TitleAndLiftersMeet, "Íslandsmeistaramót unglinga", MeetAgeGroups.None);
        await InsertParticipationAsync(TitleAndLiftersMeet, athleteId: 2, OpenCategory);

        await InsertMeetAsync(NeitherMeet, "Íslandsmeistaramót í kraftlyftingum", MeetAgeGroups.None);

        await InsertMeetAsync(StoredGroupsMeet, "Íslandsmeistaramót öldunga", MeetAgeGroups.Juniors);
        await InsertParticipationAsync(StoredGroupsMeet, athleteId: 2, OpenCategory);

        await _dbContext.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task GivesMeetWithNoLiftersTheGroupsItsTitleNames()
    {
        // Act
        MeetAgeGroups ageGroups = await GetAgeGroupsAsync(TitleOnlyMeet);

        // Assert
        ageGroups.ShouldBe(MeetAgeGroups.Juniors);
    }

    [Fact]
    public async Task GivesMeetWhoseTitleNamesNoGroupTheGroupsOfItsActiveLifters()
    {
        // Act
        MeetAgeGroups ageGroups = await GetAgeGroupsAsync(LiftersOnlyMeet);

        // Assert
        ageGroups.ShouldBe(MeetAgeGroups.Open | MeetAgeGroups.Masters);
    }

    [Fact]
    public async Task GivesMeetTheGroupsOfItsTitleAndItsLifters()
    {
        // Act
        MeetAgeGroups ageGroups = await GetAgeGroupsAsync(TitleAndLiftersMeet);

        // Assert
        ageGroups.ShouldBe(MeetAgeGroups.Juniors | MeetAgeGroups.Open);
    }

    [Fact]
    public async Task GivesMeetWithNeitherTitleGroupsNorLiftersAllThreeGroups()
    {
        // Act
        MeetAgeGroups ageGroups = await GetAgeGroupsAsync(NeitherMeet);

        // Assert
        ageGroups.ShouldBe(MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters);
    }

    [Fact]
    public async Task KeepsStoredGroupsAndAddsTheGroupOfALifterOutsideThem()
    {
        // Act
        MeetAgeGroups ageGroups = await GetAgeGroupsAsync(StoredGroupsMeet);

        // Assert
        ageGroups.ShouldBe(MeetAgeGroups.Juniors | MeetAgeGroups.Open);
    }

    [Fact]
    public async Task MakesOpenTheColumnDefault()
    {
        // Act
        string definition = await _dbContext.Database
            .SqlQuery<string>($"SELECT definition AS Value FROM sys.default_constraints WHERE name = 'DF_Meets_AgeGroups'")
            .SingleAsync(TestContext.Current.CancellationToken);

        // Assert
        definition.ShouldBe("((2))");
    }

    private async Task<MeetAgeGroups> GetAgeGroupsAsync(int meetId) =>
        (MeetAgeGroups)await _dbContext.Database
            .SqlQuery<int>($"SELECT AgeGroups AS Value FROM dbo.Meets WHERE MeetId = {meetId}")
            .SingleAsync(TestContext.Current.CancellationToken);

    private async Task InsertAthletesAsync(params int[] athleteIds)
    {
        foreach (int athleteId in athleteIds)
        {
            string slug = $"athlete-{athleteId}";
            await _dbContext.Database.ExecuteSqlAsync(
                $"""
                SET IDENTITY_INSERT Athletes ON;
                INSERT INTO Athletes (AthleteId, Firstname, Lastname, DateOfBirth, Gender, CountryCode, Slug)
                VALUES ({athleteId}, N'Prufa', {slug}, '1990-01-01', 'm', {TestSeedConstants.Country.Code}, {slug});
                SET IDENTITY_INSERT Athletes OFF;
                """);
        }
    }

    private async Task InsertMeetAsync(int meetId, string title, MeetAgeGroups ageGroups)
    {
        string slug = $"meet-{meetId}";
        int groups = (int)ageGroups;
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowTeamPoints, ShowBodyWeight, RecordsPossible, PublishedInCalendar, IsInternational, AgeGroups)
            VALUES ({meetId}, {title}, {slug}, NULL, '2025-03-15', '2025-03-15', 1, 1, 1, 1, 1, 0, 0, 1, 1, 1, 0, {groups});
            SET IDENTITY_INSERT Meets OFF;
            """);
    }

    private async Task<int> InsertParticipationAsync(int meetId, int athleteId, int ageCategoryId)
    {
        int participationId = _nextParticipationId++;
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Participations ON;
            INSERT INTO Participations (ParticipationId, AthleteId, MeetId, Weight, WeightCategoryId, AgeCategoryId, Place, Disqualified, Squat, Benchpress, Deadlift, Total, Wilks, IPFPoints, LotNo)
            VALUES ({participationId}, {athleteId}, {meetId}, 80.5, 1, {ageCategoryId}, 1, 0, 200.0, 130.0, 250.0, 580.0, 400.0, 85.5, 1);
            SET IDENTITY_INSERT Participations OFF;
            """);
        return participationId;
    }

    private async Task InsertNominationAsync(int meetId, int athleteId, int ageCategoryId, int? participationId = null, bool waiting = false, bool withdrawn = false)
    {
        DateTime registeredOn = new(2025, 2, 1, 12, 0, 0, DateTimeKind.Utc);
        DateTime? requestedOn = waiting ? registeredOn : null;
        DateTime? withdrawnOn = withdrawn ? registeredOn.AddDays(1) : null;
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO Nominations (MeetId, AthleteId, AgeCategoryId, WeightCategoryId, RegisteredOn, RegisteredBy, RegisteredAfterDeadline, HasBoardExemption, ParticipationId, RequestedOn, RequestedBy, WithdrawnOn, WithdrawnBy)
            VALUES ({meetId}, {athleteId}, {ageCategoryId}, 1, {registeredOn}, 'seed', 0, 0, {participationId}, {requestedOn}, {(waiting ? "seed" : null)}, {withdrawnOn}, {(withdrawn ? "seed" : null)});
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
