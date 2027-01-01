using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.Tests.Shared;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Eras;

/// <summary>
/// A database of its own with an era for 2019–2027 (classes 83 and 93) and one for 2028–2099 (classes 83 and 105).
/// </summary>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
internal sealed class TwoEraDatabase : IAsyncDisposable
{
    internal const string FirstEraSlug = "first-era";
    internal const string SecondEraSlug = "second-era";

    private const string SeedErasSql =
        """
        SET IDENTITY_INSERT Eras ON;
        INSERT INTO Eras (EraId, Title, StartDate, EndDate, Slug)
        VALUES
            (1, 'First Era',  '2019-01-01', '2027-12-31', 'first-era'),
            (2, 'Second Era', '2028-01-01', '2099-12-31', 'second-era');
        SET IDENTITY_INSERT Eras OFF;

        INSERT INTO EraWeightCategories (EraId, WeightCategoryId, FromDate, ToDate)
        VALUES
            (1, 1, '2019-01-01', '2027-12-31'),
            (1, 2, '2019-01-01', '2027-12-31'),
            (2, 1, '2028-01-01', '2099-12-31'),
            (2, 5, '2028-01-01', '2099-12-31');
        """;

    private readonly string _connectionString;

    private TwoEraDatabase(string connectionString)
    {
        _connectionString = connectionString;
        Factory = new IntegrationTestFactory(connectionString);
    }

    internal IntegrationTestFactory Factory { get; }

    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
        SqlConnection.ClearAllPools();

        SqlConnectionStringBuilder builder = new(_connectionString);
        string databaseName = builder.InitialCatalog;
        builder.InitialCatalog = "master";

        await using SqlConnection connection = new(builder.ConnectionString);
        await connection.OpenAsync();
        await using SqlCommand command = connection.CreateCommand();
        command.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]";
        await command.ExecuteNonQueryAsync();
    }

    internal static async Task<TwoEraDatabase> CreateAsync(SqlServerFixture sqlServer)
    {
        string connectionString = await sqlServer.CreateMigratedDatabaseAsync();

        DbContextOptions<ResultsDbContext> options = new DbContextOptionsBuilder<ResultsDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        await using (ResultsDbContext dbContext = new(options))
        {
            await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedUsersAndRoles());
            await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedClub());
            await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedAthlete());
            await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SetAthleteClubSql());
            await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedAgeCategories());
            await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedWeightCategories());
            await dbContext.Database.ExecuteSqlRawAsync(SeedErasSql);
        }

        return new TwoEraDatabase(connectionString);
    }

    /// <summary>
    /// Builds a host whose clock stands still. The caller disposes it.
    /// </summary>
    internal WebApplicationFactory<Program> CreateHostAt(DateTimeOffset now) =>
        Factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(new FixedTimeProvider(now))));

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
