using System.Diagnostics.CodeAnalysis;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class AddMeetOperatorRoleMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261226230414_AddPasswordResetLinks";

    private const int AdminRoleId = 1;
    private const string OperatorUsername = "operator";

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
            INSERT INTO Roles (RoleId, RoleName) VALUES ({AdminRoleId}, 'Admin');
            INSERT INTO Users (Username, Password) VALUES ({OperatorUsername}, 'secret');
            """);
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task AddsMeetOperatorRoleAfterExistingRoles()
    {
        // Act
        await _dbContext.Database.MigrateAsync(TestContext.Current.CancellationToken);

        // Assert
        List<RoleRow> roles = await RolesAsync();
        roles.ShouldBe([new RoleRow(AdminRoleId, "Admin"), new RoleRow(AdminRoleId + 1, "MeetOperator")]);
    }

    [Fact]
    public async Task KeepsExistingMeetOperatorRole_WhenAlreadyPresent()
    {
        // Arrange
        const int existingRoleId = 7;
        await _dbContext.Database.ExecuteSqlAsync(
            $"INSERT INTO Roles (RoleId, RoleName) VALUES ({existingRoleId}, 'MeetOperator')",
            TestContext.Current.CancellationToken);

        // Act
        await _dbContext.Database.MigrateAsync(TestContext.Current.CancellationToken);

        // Assert
        List<RoleRow> roles = await RolesAsync();
        roles.ShouldBe([new RoleRow(AdminRoleId, "Admin"), new RoleRow(existingRoleId, "MeetOperator")]);
    }

    [Fact]
    public async Task RemovesMeetOperatorRoleAndItsAssignments_WhenRolledBack()
    {
        // Arrange
        await _dbContext.Database.MigrateAsync(TestContext.Current.CancellationToken);
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO UserRoles (UserId, RoleId)
            SELECT u.UserId, r.RoleId
            FROM Users u
            CROSS JOIN Roles r
            WHERE u.Username = {OperatorUsername};
            """,
            TestContext.Current.CancellationToken);

        // Act
        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);

        // Assert
        List<RoleRow> roles = await RolesAsync();
        roles.ShouldBe([new RoleRow(AdminRoleId, "Admin")]);
        List<string> operatorRoles = await _dbContext.Database
            .SqlQuery<string>(
                $"""
                SELECT r.RoleName AS Value
                FROM dbo.UserRoles ur
                JOIN dbo.Users u ON u.UserId = ur.UserId
                JOIN dbo.Roles r ON r.RoleId = ur.RoleId
                WHERE u.Username = {OperatorUsername}
                """)
            .ToListAsync(TestContext.Current.CancellationToken);
        operatorRoles.ShouldBe(["Admin"]);
    }

    private async Task<List<RoleRow>> RolesAsync()
    {
        return await _dbContext.Database
            .SqlQuery<RoleRow>($"SELECT RoleId, RoleName FROM dbo.Roles ORDER BY RoleId")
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

    private sealed record class RoleRow(int RoleId, string RoleName);
}
