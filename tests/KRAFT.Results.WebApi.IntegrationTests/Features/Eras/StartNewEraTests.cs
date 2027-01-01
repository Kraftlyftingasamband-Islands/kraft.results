using System.Globalization;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.Features.EraWeightCategories;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Eras;

public sealed class StartNewEraTests(StartNewEraTests.StartedEra started) : IClassFixture<StartNewEraTests.StartedEra>
{
    private const string EndedEraSlug = "ended-era";
    private const string NewEraSlug = "new-era";
    private const string NewEraTitle = "Nýtt tímabil '28";
    private const string ReplacedEraTitle = "ÍSÍ '19 til '27";

    private static readonly DateOnly NewEraStart = new(2028, 1, 1);
    private static readonly DateOnly NewEraEnd = new(2098, 12, 31);
    private static readonly DateOnly DayBefore = new(2027, 12, 31);

    private readonly ResultsDbContext _dbContext = started.Database.DbContext;

    [Fact]
    public async Task EndsTheContainingEraTheDayBefore_AndKeepsItsSlug()
    {
        // Act
        Era era = await GetEraAsync(EndedEraSlug);

        // Assert
        era.StartDate.ShouldBe(new DateOnly(2019, 1, 1));
        era.EndDate.ShouldBe(DayBefore);
        era.Title.ShouldBe(ReplacedEraTitle);
    }

    [Fact]
    public async Task LeavesAnEarlierEraAsItWas()
    {
        // Act
        Era era = await GetEraAsync("earlier-era");
        List<string> links = await GetLinksAsync("earlier-era");

        // Assert
        era.Title.ShouldBe("Earlier Era");
        era.EndDate.ShouldBe(new DateOnly(2018, 12, 31));
        links.ShouldBe(["83-m 2011-01-01 2018-12-31"]);
    }

    [Fact]
    public async Task EndsTheClassLinksOfTheEndedEra_ExceptOneThatEndedEarlier()
    {
        // Act
        List<string> links = await GetLinksAsync(EndedEraSlug);

        // Assert
        links.ShouldBe(
            [
                "120-m 2019-01-01 2023-12-31",
                "63-f 2019-01-01 2027-12-31",
                "72-f 2019-01-01 2027-12-31",
                "74-m-jr 2019-01-01 2027-12-31",
                "83-m 2019-01-01 2027-12-31",
                "93-m 2019-01-01 2027-12-31",
            ],
            ignoreOrder: true);
    }

    [Fact]
    public async Task AddsTheNewEra()
    {
        // Act
        Era era = await GetEraAsync(NewEraSlug);

        // Assert
        era.Title.ShouldBe(NewEraTitle);
        era.StartDate.ShouldBe(NewEraStart);
        era.EndDate.ShouldBe(NewEraEnd);
    }

    [Fact]
    public async Task LinksEachListedClassOnceForTheWholeEra()
    {
        // Act
        List<string> links = await GetLinksAsync(NewEraSlug);

        // Assert
        links.ShouldBe(
            [
                "74-m 2028-01-01 2098-12-31",
                "83-m 2028-01-01 2098-12-31",
                "94-m 2028-01-01 2098-12-31",
                "63-f 2028-01-01 2098-12-31",
                "69-f 2028-01-01 2098-12-31",
            ],
            ignoreOrder: true);
    }

    [Fact]
    public async Task AddsOnlyTheClassesThatDoNotExist()
    {
        // Act
        List<WeightCategory> classes = await _dbContext.Set<WeightCategory>()
            .AsNoTracking()
            .OrderBy(x => x.WeightCategoryId)
            .ToListAsync(TestContext.Current.CancellationToken);

        // Assert
        classes.Select(x => (x.Gender.Value, x.Title, x.Slug, x.MinWeight, x.MaxWeight, x.JuniorsOnly)).ShouldBe(
            [
                ("m", "83", "83-m", 74.01m, 83m, false),
                ("m", "93", "93-m", 83.01m, 93m, false),
                ("f", "63", "63-f", 57.01m, 63m, false),
                ("f", "72", "72-f", 63.01m, 72m, false),
                ("m", "74", "74-m-jr", 66.01m, 74m, true),
                ("m", "120", "120-m", 105.01m, 120m, false),
                ("m", "74", "74-m", 66.01m, 74m, false),
                ("m", "94", "94-m", 83.01m, 94m, false),
                ("f", "69", "69-f", 63.01m, 69m, false),
            ]);
    }

    [Theory]
    [InlineData(NewEraSlug, "m", "74,83,94")]
    [InlineData(NewEraSlug, "f", "63,69")]
    [InlineData(EndedEraSlug, "m", "83,93")]
    [InlineData(EndedEraSlug, "f", "63,72")]
    public async Task Board_ListsExactlyTheClassesOfTheEra(string era, string gender, string expected)
    {
        // Arrange
        using HttpClient client = started.Factory.CreateClient();

        // Act
        List<RecordGroup>? groups = await client.GetFromJsonAsync<List<RecordGroup>>(
            $"/records?gender={gender}&ageCategory=open&era={era}",
            CancellationToken.None);

        // Assert
        groups.ShouldNotBeNull().ShouldNotBeEmpty();
        groups.ShouldAllBe(g => string.Join(',', g.Records.Select(r => r.WeightCategory)) == expected);
    }

    [Theory]
    [InlineData("2027-12-31", "m", 90, "93-m")]
    [InlineData("2028-01-01", "m", 90, "94-m")]
    [InlineData("2027-12-31", "m", 80, "83-m")]
    [InlineData("2028-01-01", "m", 80, "83-m")]
    [InlineData("2027-12-31", "f", 65, "72-f")]
    [InlineData("2028-01-01", "f", 65, "69-f")]
    public async Task Meet_ResolvesToTheClassesOfItsDate(string meetDate, string gender, int bodyWeight, string expected)
    {
        // Arrange
        WeightCategoryResolver resolver = new(_dbContext);

        // Act
        WeightCategory? weightClass = await resolver.ResolveAsync(
            DateOnly.ParseExact(meetDate, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToDateTime(TimeOnly.MinValue),
            Gender.Parse(gender),
            "open",
            bodyWeight,
            TestContext.Current.CancellationToken);

        // Assert
        weightClass.ShouldNotBeNull().Slug.ShouldBe(expected);
    }

    private async Task<Era> GetEraAsync(string slug) =>
        await _dbContext.Set<Era>()
            .AsNoTracking()
            .SingleAsync(x => x.Slug == slug, TestContext.Current.CancellationToken);

    private async Task<List<string>> GetLinksAsync(string eraSlug)
    {
        List<EraWeightCategory> links = await _dbContext.Set<EraWeightCategory>()
            .AsNoTracking()
            .Include(x => x.WeightCategory)
            .Where(x => x.Era.Slug == eraSlug)
            .ToListAsync(TestContext.Current.CancellationToken);

        return links.ConvertAll(x => $"{x.WeightCategory.Slug} {x.FromDate:yyyy-MM-dd} {x.ToDate:yyyy-MM-dd}");
    }

    public sealed class StartedEra(SqlServerFixture sqlServer) : IAsyncLifetime
    {
        private const string SeedSql =
            """
            SET IDENTITY_INSERT Eras ON;
            INSERT INTO Eras (EraId, Title, StartDate, EndDate, Slug)
            VALUES
                (1, 'Earlier Era', '2011-01-01', '2018-12-31', 'earlier-era'),
                (2, 'Ended Era',   '2019-01-01', '2099-12-31', 'ended-era');
            SET IDENTITY_INSERT Eras OFF;

            SET IDENTITY_INSERT WeightCategories ON;
            INSERT INTO WeightCategories (WeightCategoryId, Title, MinWeight, MaxWeight, Gender, JuniorsOnly, Slug)
            VALUES
                (1, '83',   74.01,  83.00, 'm', 0, '83-m'),
                (2, '93',   83.01,  93.00, 'm', 0, '93-m'),
                (3, '63',   57.01,  63.00, 'f', 0, '63-f'),
                (4, '72',   63.01,  72.00, 'f', 0, '72-f'),
                (5, '74',   66.01,  74.00, 'm', 1, '74-m-jr'),
                (6, '120', 105.01, 120.00, 'm', 0, '120-m');
            SET IDENTITY_INSERT WeightCategories OFF;

            INSERT INTO EraWeightCategories (EraId, WeightCategoryId, FromDate, ToDate)
            VALUES
                (1, 1, '2011-01-01', '2018-12-31'),
                (2, 1, '2019-01-01', '2099-12-31'),
                (2, 2, '2019-01-01', NULL),
                (2, 3, '2019-01-01', '2099-12-31'),
                (2, 4, '2019-01-01', NULL),
                (2, 5, '2019-01-01', '2028-01-01'),
                (2, 6, '2019-01-01', '2023-12-31');
            """;

        private NewEraDatabase _database = null!;

        internal NewEraDatabase Database => _database;

        internal IntegrationTestFactory Factory { get; private set; } = null!;

        public async ValueTask InitializeAsync()
        {
            _database = await NewEraDatabase.CreateAsync(sqlServer, SeedSql + BaseSeedSql.SeedAgeCategories());
            Factory = new IntegrationTestFactory(_database.ConnectionString);

            await _database.StartNewEraAsync(
                new NewEra(NewEraTitle, NewEraSlug, NewEraStart, NewEraEnd),
                [
                    new NewWeightClass(Gender.Male, "74", "74-m", 66.01m, 74m, juniorsOnly: false),
                    new NewWeightClass(Gender.Male, "83 kg", "83-kg-m", 74.01m, 83m, juniorsOnly: false),
                    new NewWeightClass(Gender.Male, "94", "94-m", 83.01m, 94m, juniorsOnly: false),
                    new NewWeightClass(Gender.Female, "63", "63-f", 57.01m, 63m, juniorsOnly: false),
                    new NewWeightClass(Gender.Female, "69", "69-f", 63.01m, 69m, juniorsOnly: false),
                ],
                ReplacedEraTitle);
        }

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await _database.DisposeAsync();
        }
    }
}
