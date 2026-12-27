using System.Diagnostics.CodeAnalysis;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class RemoveEditorRoleMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261223153311_AddClubHistory";
    private const string MigrationUnderTest = "20261223231907_RemoveEditorRole";

    private const int AdminRoleId = 1;
    private const int EditorRoleId = 2;
    private const string AdminAndEditorUsername = "admin-and-editor";
    private const string EditorOnlyUsername = "editor-only";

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

        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO Roles (RoleId, RoleName) VALUES ({AdminRoleId}, 'Admin'), ({EditorRoleId}, 'Editor');
            INSERT INTO Users (Username, Password) VALUES ({AdminAndEditorUsername}, 'secret'), ({EditorOnlyUsername}, 'secret');
            INSERT INTO UserRoles (UserId, RoleId)
            SELECT u.UserId, r.RoleId
            FROM Users u
            CROSS JOIN Roles r
            WHERE u.Username = {AdminAndEditorUsername}
               OR (u.Username = {EditorOnlyUsername} AND r.RoleId = {EditorRoleId});
            """);

        await _dbContext.GetService<IMigrator>().MigrateAsync(MigrationUnderTest);
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task KeepsAdmin_WhenAccountAlsoHadEditor()
    {
        // Act
        List<string> roles = await RoleNamesOfAsync(AdminAndEditorUsername);

        // Assert
        roles.ShouldBe(["Admin"]);
    }

    [Fact]
    public async Task KeepsAccountWithNoRole_WhenAccountOnlyHadEditor()
    {
        // Act
        int accounts = await _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM dbo.Users WHERE Username = {EditorOnlyUsername}")
            .SingleAsync(TestContext.Current.CancellationToken);
        List<string> roles = await RoleNamesOfAsync(EditorOnlyUsername);

        // Assert
        accounts.ShouldBe(1);
        roles.ShouldBeEmpty();
    }

    [Fact]
    public async Task DeletesEditorRole()
    {
        // Act
        List<string> roleNames = await _dbContext.Database
            .SqlQuery<string>($"SELECT RoleName AS Value FROM dbo.Roles ORDER BY RoleName")
            .ToListAsync(TestContext.Current.CancellationToken);

        // Assert
        roleNames.ShouldBe(["Admin"]);
    }

    [Fact]
    public async Task RestoresEditorRoleWithoutAssignments_WhenRolledBack()
    {
        // Act
        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);

        // Assert
        List<string> roleNames = await _dbContext.Database
            .SqlQuery<string>($"SELECT RoleName AS Value FROM dbo.Roles ORDER BY RoleName")
            .ToListAsync(TestContext.Current.CancellationToken);
        roleNames.ShouldBe(["Admin", "Editor"]);
        List<string> roles = await RoleNamesOfAsync(EditorOnlyUsername);
        roles.ShouldBeEmpty();
    }

    private async Task<List<string>> RoleNamesOfAsync(string username)
    {
        return await _dbContext.Database
            .SqlQuery<string>(
                $"""
                SELECT r.RoleName AS Value
                FROM dbo.UserRoles ur
                JOIN dbo.Users u ON u.UserId = ur.UserId
                JOIN dbo.Roles r ON r.RoleId = ur.RoleId
                WHERE u.Username = {username}
                ORDER BY r.RoleName
                """)
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    private async Task ExecuteOnMasterAsync(string sql)
    {
        string masterConnectionString = new SqlConnectionStringBuilder(sqlServer.ConnectionString)
        {
            InitialCatalog = "master",
        }.ConnectionString;

        await using SqlConnection connection = new(masterConnectionString);
        await using SqlCommand command = new(sql, connection);
        await connection.OpenAsync();
        await command.ExecuteNonQueryAsync();
    }
}
