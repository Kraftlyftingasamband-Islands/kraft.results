using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.Features.EraWeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Eras;

public sealed class StartNewEraOnOtherDataTests(SqlServerFixture sqlServer)
{
    private const string SeedEraSql =
        """
        INSERT INTO Eras (Title, StartDate, EndDate, Slug)
        VALUES ('Ended Era', '2019-01-01', '2099-12-31', 'ended-era');
        """;

    // Classes 1 to 3 have the same limits, and so do 4 and 5
    private const string SeedDuplicateClassesSql =
        SeedEraSql +
        """
        SET IDENTITY_INSERT WeightCategories ON;
        INSERT INTO WeightCategories (WeightCategoryId, Title, MinWeight, MaxWeight, Gender, JuniorsOnly, Slug)
        VALUES
            (1, '83', 74.01, 83.00, 'm', 0, '83-a'),
            (2, '83', 74.01, 83.00, 'm', 0, '83-b'),
            (3, '83', 74.01, 83.00, 'm', 0, '83-c'),
            (4, '93', 83.01, 93.00, 'm', 0, '93-a'),
            (5, '93', 83.01, 93.00, 'm', 0, '93-b');
        SET IDENTITY_INSERT WeightCategories OFF;

        INSERT INTO EraWeightCategories (EraId, WeightCategoryId, FromDate, ToDate)
        SELECT EraId, WeightCategoryId, '2019-01-01', '2099-12-31'
        FROM Eras CROSS JOIN WeightCategories
        WHERE WeightCategoryId IN (2, 3);
        """;

    private static readonly NewEra NewEra = new("New Era", "new-era", new DateOnly(2028, 1, 1), new DateOnly(2099, 12, 31));

    private static readonly IReadOnlyList<NewWeightClass> Classes =
    [
        new(Gender.Male, "83", "83-m", 74.01m, 83m, juniorsOnly: false),
        new(Gender.Male, "93", "93-m", 83.01m, 93m, juniorsOnly: false),
    ];

    [Fact]
    public async Task DoesNothing_WhenThereAreNoEras()
    {
        // Arrange
        await using NewEraDatabase database = await NewEraDatabase.CreateAsync(sqlServer, "SELECT 1;");

        // Act
        await database.StartNewEraAsync(NewEra, Classes);

        // Assert
        string rows = await database.ReadAllRowsAsync();
        rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReusesTheLowestClassOfTheEndedEra_ThenTheLowestOfAll_WhenSeveralMatch()
    {
        // Arrange
        await using NewEraDatabase database = await NewEraDatabase.CreateAsync(sqlServer, SeedDuplicateClassesSql);

        // Act
        await database.StartNewEraAsync(NewEra, Classes);

        // Assert
        List<int> linked = await database.DbContext.Set<EraWeightCategory>()
            .Where(x => x.Era.Slug == NewEra.Slug)
            .Select(x => x.WeightCategoryId)
            .ToListAsync(TestContext.Current.CancellationToken);
        linked.ShouldBe([2, 4], ignoreOrder: true);
    }

    [Fact]
    public async Task KeepsTheTitleOfTheReplacedEra_WhenNoNewTitleIsGiven()
    {
        // Arrange
        await using NewEraDatabase database = await NewEraDatabase.CreateAsync(sqlServer, SeedEraSql);

        // Act
        await database.StartNewEraAsync(NewEra, Classes);

        // Assert
        Era ended = await database.DbContext.Set<Era>()
            .SingleAsync(x => x.Slug == "ended-era", TestContext.Current.CancellationToken);
        ended.EndDate.ShouldBe(new DateOnly(2027, 12, 31));
        ended.Title.ShouldBe("Ended Era");
    }

    [Fact]
    public async Task ChangesNothing_WhenAWriteFailsOutsideATransaction()
    {
        // Arrange
        await using NewEraDatabase database = await NewEraDatabase.CreateAsync(
            sqlServer,
            SeedEraSql + "ALTER TABLE EraWeightCategories ADD CONSTRAINT CK_RefuseLinks CHECK (EraId < 0);");
        string before = await database.ReadAllRowsAsync();

        // Act
        await Should.ThrowAsync<SqlException>(() => database.StartNewEraOutsideTheMigratorAsync(NewEra, Classes));

        // Assert
        string after = await database.ReadAllRowsAsync();
        after.ShouldBe(before);
    }
}
