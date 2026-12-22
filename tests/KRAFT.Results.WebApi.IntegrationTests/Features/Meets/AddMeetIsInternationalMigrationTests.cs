using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.Tests.Shared;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class AddMeetIsInternationalMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261222000117_MakeMeetSlugUnique";

    private static readonly IReadOnlyList<SeedMeet> WholeWordTitleMatches =
    [
        new(101, "IPF Classic Worlds", null),
        new(102, "EM (epf) unglinga", null),
        new(103, "NPF-mót í bekkpressu", null),
        new(104, "WEPF: Western Europe", null),
        new(105, "The IWGA World Games", null),
        new(106, "World Classic Open", null),
        new(107, "EUROPEAN Open", null),
        new(108, "Nordic Championships", null),
    ];

    private static readonly IReadOnlyList<SeedMeet> NonWholeWordTitles =
    [
        new(201, "Worlds apart mót", null),
        new(202, "IPFX bikarmót", null),
        new(203, "Europeans bekkur", null),
        new(204, "Nordically fun", null),
        new(205, "NPFá mót", null),
    ];

    private static readonly IReadOnlyList<SeedMeet> SubstringTitleMatches =
    [
        new(301, "Heimsmeistaramót í kraftlyftingum", null),
        new(302, "HEIMSLEIKAR", null),
        new(303, "Evrópumót unglinga", null),
        new(304, "Norðurlandamót", null),
        new(305, "Smáþjóðaleikar", null),
        new(306, "Sheffield Powerlifting", null),
        new(307, "special olympics leikar", null),
        new(308, "ArnoldClassic", null),
    ];

    private static readonly IReadOnlyList<SeedMeet> PlaceMatches =
    [
        new(401, "Landskeppni 1", "Oslo, Norway"),
        new(402, "Landskeppni 2", "Stockholm, SWEDEN"),
        new(403, "Landskeppni 3", "Denmark"),
        new(404, "Landskeppni 4", "Kaupmannahöfn, Danmörk"),
        new(405, "Landskeppni: Ísland - Skotland", "Glasgow, Scotland"),
        new(406, "Landskeppni 6", "london, england"),
        new(407, "Landskeppni 7", "Orlando USA"),
        new(408, "Landskeppni 8", "United Kingdom"),
    ];

    private static readonly IReadOnlyList<SeedMeet> DomesticMeets =
    [
        new(501, "Íslandsmeistaramót", "Reykjavík"),
        new(502, "Bikarmót", string.Empty),
        new(503, "Jólamót", null),
    ];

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

        foreach (SeedMeet meet in WholeWordTitleMatches
            .Concat(NonWholeWordTitles)
            .Concat(SubstringTitleMatches)
            .Concat(PlaceMatches)
            .Concat(DomesticMeets))
        {
            await InsertMeetAsync(meet);
        }

        await _dbContext.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task MarksInternational_WhenTitleContainsWholeWordTerm()
    {
        // Act
        IReadOnlyList<int> international = await GetInternationalMeetIdsAsync(WholeWordTitleMatches);

        // Assert
        international.ShouldBe(WholeWordTitleMatches.Select(x => x.MeetId), ignoreOrder: true);
    }

    [Fact]
    public async Task LeavesDomestic_WhenWholeWordTermIsPartOfLongerWord()
    {
        // Act
        IReadOnlyList<int> international = await GetInternationalMeetIdsAsync(NonWholeWordTitles);

        // Assert
        international.ShouldBeEmpty();
    }

    [Fact]
    public async Task MarksInternational_WhenTitleContainsSubstringTerm()
    {
        // Act
        IReadOnlyList<int> international = await GetInternationalMeetIdsAsync(SubstringTitleMatches);

        // Assert
        international.ShouldBe(SubstringTitleMatches.Select(x => x.MeetId), ignoreOrder: true);
    }

    [Fact]
    public async Task MarksInternational_WhenPlaceContainsTerm()
    {
        // Act
        IReadOnlyList<int> international = await GetInternationalMeetIdsAsync(PlaceMatches);

        // Assert
        international.ShouldBe(PlaceMatches.Select(x => x.MeetId), ignoreOrder: true);
    }

    [Fact]
    public async Task LeavesDomestic_WhenNeitherTitleNorPlaceMatches()
    {
        // Act
        IReadOnlyList<int> international = await GetInternationalMeetIdsAsync(DomesticMeets);

        // Assert
        international.ShouldBeEmpty();
    }

    private async Task<IReadOnlyList<int>> GetInternationalMeetIdsAsync(IReadOnlyList<SeedMeet> meets)
    {
        List<int> international = await _dbContext.Database
            .SqlQuery<int>($"SELECT MeetId AS Value FROM dbo.Meets WHERE IsInternational = 1")
            .ToListAsync(TestContext.Current.CancellationToken);

        return [.. international.Intersect(meets.Select(x => x.MeetId))];
    }

    private async Task InsertMeetAsync(SeedMeet meet)
    {
        string slug = $"meet-{meet.MeetId}";

        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Meets ON;
            INSERT INTO Meets (MeetId, Title, Slug, Location, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowWilks, ShowTeamPoints, ShowBodyWeight, ShowTeams, RecordsPossible, PublishedInCalendar)
            VALUES ({meet.MeetId}, {meet.Title}, {slug}, {meet.Location}, '2025-03-15', '2025-03-15', 1, 1, 1, 1, 1, 0, 1, 0, 1, 0, 1, 1);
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

    private sealed record SeedMeet(int MeetId, string Title, string? Location);
}
