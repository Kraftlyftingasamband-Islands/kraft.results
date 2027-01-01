using System.Globalization;

using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.Data.SqlClient;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Eras;

public sealed class StartNewEraConflictTests(StartNewEraConflictTests.ExistingEras existing) : IClassFixture<StartNewEraConflictTests.ExistingEras>
{
    [Theory]
    [InlineData("2035-01-01", "2036-12-31", "new-era", "94-m", "no era contains 2035-01-01")]
    [InlineData("2046-01-01", "2099-12-31", "new-era", "94-m", "more than one era contains 2046-01-01: 'third-era', 'fourth-era'")]
    [InlineData("2019-01-01", "2029-12-31", "new-era", "94-m", "era 'second-era' already starts on 2019-01-01")]
    [InlineData("2028-01-01", "2040-01-01", "new-era", "94-m", "era 'third-era' starts within the new era, on 2040-01-01")]
    [InlineData("2028-01-01", "2030-12-31", "first-era", "94-m", "the slug 'first-era' is taken by another era")]
    [InlineData("2028-01-01", "2030-12-31", "second-era", "94-m", "the slug 'second-era' is taken by another era")]
    [InlineData("2028-01-01", "2030-12-31", "new-era", "93-m", "the slug '93-m' of an added weight class is taken")]
    public async Task StopsWithTheProblem_AndChangesNothing(string startDate, string endDate, string eraSlug, string classSlug, string problem)
    {
        // Arrange
        string before = await existing.Database.ReadAllRowsAsync();
        NewEra era = new("New Era", eraSlug, ParseDate(startDate), ParseDate(endDate));

        // Act
        SqlException exception = await Should.ThrowAsync<SqlException>(() => existing.Database.StartNewEraAsync(
            era,
            [
                new NewWeightClass(Gender.Male, "83", "83-m", 74.01m, 83m, juniorsOnly: false),
                new NewWeightClass(Gender.Male, "94", classSlug, 83.01m, 94m, juniorsOnly: false),
            ],
            "Replaced Era"));

        // Assert
        exception.Message.ShouldBe($"Cannot start the record era '{eraSlug}': {problem}.");
        string after = await existing.Database.ReadAllRowsAsync();
        after.ShouldBe(before);
    }

    private static DateOnly ParseDate(string date) => DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public sealed class ExistingEras(SqlServerFixture sqlServer) : IAsyncLifetime
    {
        // No era contains 2032 to 2039, and two contain 2045 to 2049
        private const string SeedSql =
            """
            INSERT INTO Eras (Title, StartDate, EndDate, Slug)
            VALUES
                ('First Era',  '2011-01-01', '2018-12-31', 'first-era'),
                ('Second Era', '2019-01-01', '2031-12-31', 'second-era'),
                ('Third Era',  '2040-01-01', '2049-12-31', 'third-era'),
                ('Fourth Era', '2045-01-01', '2060-12-31', 'fourth-era');

            INSERT INTO WeightCategories (Title, MinWeight, MaxWeight, Gender, JuniorsOnly, Slug)
            VALUES
                ('83', 74.01, 83.00, 'm', 0, '83-m'),
                ('93', 83.01, 93.00, 'm', 0, '93-m');

            INSERT INTO EraWeightCategories (EraId, WeightCategoryId, FromDate, ToDate)
            SELECT e.EraId, wc.WeightCategoryId, e.StartDate, NULL
            FROM Eras e CROSS JOIN WeightCategories wc;
            """;

        private NewEraDatabase _database = null!;

        internal NewEraDatabase Database => _database;

        public async ValueTask InitializeAsync() => _database = await NewEraDatabase.CreateAsync(sqlServer, SeedSql);

        public async ValueTask DisposeAsync() => await _database.DisposeAsync();
    }
}
