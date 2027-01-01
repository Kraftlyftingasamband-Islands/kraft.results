using System.Diagnostics.CodeAnalysis;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using Testcontainers.MsSql;

[assembly: AssemblyFixture(typeof(KRAFT.Results.WebApi.IntegrationTests.SqlServerFixture))]

namespace KRAFT.Results.WebApi.IntegrationTests;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class SqlServerFixture : IAsyncLifetime
{
    private const string TemplateDatabaseName = "kraft_template";
    private const string DataDirectory = "/var/opt/mssql/data";
    private const string TemplateBackupPath = $"{DataDirectory}/{TemplateDatabaseName}.bak";

    // Many collections restore at the same time, which on a slow machine exceeds the 30-second default.
    private const int CommandTimeoutSeconds = 300;

    private readonly MsSqlContainer _dbContainer = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .WithEnvironment("ACCEPT_EULA", "Y")
        .Build();

    private readonly Lazy<Task> _templateBackup;

    public SqlServerFixture()
    {
        _templateBackup = new(BackUpMigratedTemplateAsync);
    }

    internal string ConnectionString => _dbContainer.GetConnectionString();

    async ValueTask IAsyncLifetime.InitializeAsync()
    {
        await _dbContainer.StartAsync();
    }

    async ValueTask IAsyncDisposable.DisposeAsync()
    {
        await _dbContainer.DisposeAsync();
    }

    internal async Task<string> CreateMigratedDatabaseAsync()
    {
        await _templateBackup.Value;

        string databaseName = $"kraft_test_{Guid.NewGuid():N}";

        await ExecuteOnMasterAsync(
            $"""
            RESTORE DATABASE [{databaseName}] FROM DISK = N'{TemplateBackupPath}'
            WITH MOVE N'{TemplateDatabaseName}' TO N'{DataDirectory}/{databaseName}.mdf',
                 MOVE N'{TemplateDatabaseName}_log' TO N'{DataDirectory}/{databaseName}_log.ldf'
            """);

        return ConnectionStringTo(databaseName);
    }

    private async Task BackUpMigratedTemplateAsync()
    {
        await ExecuteOnMasterAsync($"CREATE DATABASE [{TemplateDatabaseName}]");

        await using (ResultsDbContext dbContext = new(new DbContextOptionsBuilder<ResultsDbContext>()
            .UseSqlServer(ConnectionStringTo(TemplateDatabaseName))
            .Options))
        {
            await dbContext.Database.MigrateAsync();
        }

        await ExecuteOnMasterAsync($"BACKUP DATABASE [{TemplateDatabaseName}] TO DISK = N'{TemplateBackupPath}' WITH INIT, COPY_ONLY");
    }

    private string ConnectionStringTo(string databaseName) =>
        new SqlConnectionStringBuilder(ConnectionString)
        {
            InitialCatalog = databaseName,
        }.ConnectionString;

    private async Task ExecuteOnMasterAsync(string sql)
    {
        await using SqlConnection connection = new(ConnectionStringTo("master"));
        await connection.OpenAsync();
        await using SqlCommand command = new(sql, connection) { CommandTimeout = CommandTimeoutSeconds };
        await command.ExecuteNonQueryAsync();
    }
}
