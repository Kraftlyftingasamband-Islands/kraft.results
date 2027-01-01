using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using KRAFT.Results.WebApi.Features.Eras;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Eras;

/// <summary>
/// A migrated database of its own on which <see cref="EraMigrationExtensions.StartNewEra"/> is run as the migrator would.
/// </summary>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
internal sealed class NewEraDatabase : IAsyncDisposable
{
    private NewEraDatabase(string connectionString)
    {
        ConnectionString = connectionString;
        DbContext = new ResultsDbContext(new DbContextOptionsBuilder<ResultsDbContext>()
            .UseSqlServer(connectionString)
            .Options);
    }

    internal string ConnectionString { get; }

    internal ResultsDbContext DbContext { get; }

    public async ValueTask DisposeAsync()
    {
        await DbContext.DisposeAsync();
        SqlConnection.ClearAllPools();

        SqlConnectionStringBuilder builder = new(ConnectionString);
        string databaseName = builder.InitialCatalog;
        builder.InitialCatalog = "master";

        await ExecuteAsync(
            builder.ConnectionString,
            $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]");
    }

    internal static async Task<NewEraDatabase> CreateAsync(SqlServerFixture sqlServer, string seedSql)
    {
        NewEraDatabase database = new(await sqlServer.CreateMigratedDatabaseAsync());
        await database.ExecuteAsync(seedSql);

        return database;
    }

    internal async Task ExecuteAsync(string sql) => await ExecuteAsync(ConnectionString, sql);

    internal async Task StartNewEraAsync(NewEra era, IReadOnlyList<NewWeightClass> classes, string? replacedEraTitle = null) =>
        await DbContext.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(
            GenerateCommands(era, classes, replacedEraTitle),
            DbContext.GetService<IRelationalConnection>());

    internal async Task StartNewEraOutsideTheMigratorAsync(NewEra era, IReadOnlyList<NewWeightClass> classes)
    {
        foreach (MigrationCommand command in GenerateCommands(era, classes, replacedEraTitle: null))
        {
            await ExecuteAsync(command.CommandText);
        }
    }

    /// <summary>
    /// Reads every row of the three tables the helper writes.
    /// </summary>
    internal async Task<string> ReadAllRowsAsync() =>
        await DbContext.Database
            .SqlQuery<string>(
                $"""
                SELECT CONCAT(
                    (SELECT * FROM dbo.Eras ORDER BY EraId FOR JSON PATH),
                    (SELECT * FROM dbo.WeightCategories ORDER BY WeightCategoryId FOR JSON PATH),
                    (SELECT * FROM dbo.EraWeightCategories ORDER BY EraWeightCategoryId FOR JSON PATH)) AS Value
                """)
            .SingleAsync(TestContext.Current.CancellationToken);

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync();
        await using SqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private IReadOnlyList<MigrationCommand> GenerateCommands(NewEra era, IReadOnlyList<NewWeightClass> classes, string? replacedEraTitle)
    {
        MigrationBuilder migrationBuilder = new(DbContext.Database.ProviderName);
        CultureInfo culture = CultureInfo.CurrentCulture;

        try
        {
            // A developer's machine can write decimals with a comma
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("is-IS");
            migrationBuilder.StartNewEra(era, classes, replacedEraTitle);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        return DbContext.GetService<IMigrationsSqlGenerator>().Generate(migrationBuilder.Operations);
    }
}
