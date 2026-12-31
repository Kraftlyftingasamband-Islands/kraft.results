using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.Tests.Shared;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class SqlServerFixtureTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private readonly List<string> _connectionStrings = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearAllPools();

        string masterConnectionString = new SqlConnectionStringBuilder(sqlServer.ConnectionString)
        {
            InitialCatalog = "master",
        }.ConnectionString;

        await using SqlConnection connection = new(masterConnectionString);
        await connection.OpenAsync();

        foreach (string connectionString in _connectionStrings)
        {
            string databaseName = new SqlConnectionStringBuilder(connectionString).InitialCatalog;
            await using SqlCommand command = new(
                $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]",
                connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task HasNoPendingMigrations_WhenDatabaseIsRestored()
    {
        // Arrange
        await using ResultsDbContext dbContext = await RestoreDatabaseAsync();

        // Act
        IEnumerable<string> pending = await dbContext.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken);

        // Assert
        pending.ShouldBeEmpty();
    }

    [Fact]
    public async Task DoesNotShareRows_WhenTwoDatabasesAreRestored()
    {
        // Arrange
        await using ResultsDbContext first = await RestoreDatabaseAsync();
        await using ResultsDbContext second = await RestoreDatabaseAsync();

        // Act
        await first.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedClub(), TestContext.Current.CancellationToken);

        // Assert
        (await CountClubsAsync(first)).ShouldBe(1);
        (await CountClubsAsync(second)).ShouldBe(0);
    }

    private static Task<int> CountClubsAsync(ResultsDbContext dbContext) =>
        dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM dbo.Teams")
            .SingleAsync(TestContext.Current.CancellationToken);

    private async Task<ResultsDbContext> RestoreDatabaseAsync()
    {
        string connectionString = await sqlServer.CreateMigratedDatabaseAsync();
        _connectionStrings.Add(connectionString);

        return new ResultsDbContext(new DbContextOptionsBuilder<ResultsDbContext>()
            .UseSqlServer(connectionString)
            .Options);
    }
}
