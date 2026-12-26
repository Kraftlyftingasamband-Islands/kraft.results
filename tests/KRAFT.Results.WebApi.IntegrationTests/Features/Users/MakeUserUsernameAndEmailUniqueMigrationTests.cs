using System.Diagnostics.CodeAnalysis;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class MakeUserUsernameAndEmailUniqueMigrationTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PreviousMigration = "20261225232528_AddUserAnswersSeenOn";
    private const int MaxUsernameLength = 50;

    private static readonly string LongName = new('a', MaxUsernameLength);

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

        await InsertUserAsync(101, "jon", null);
        await InsertUserAsync(102, "JON", null);
        await InsertUserAsync(103, "Jon", null);
        await InsertUserAsync(104, "jon2", null);
        await InsertUserAsync(201, LongName, null);
        await InsertUserAsync(202, LongName.ToUpperInvariant(), null);
        await InsertUserAsync(203, new string('a', MaxUsernameLength - 1) + "2", null);
        await InsertUserAsync(301, "first-mail", "anna@example.com");
        await InsertUserAsync(302, "second-mail", "ANNA@Example.com");
        await InsertUserAsync(401, "empty-mail", string.Empty);
        await InsertUserAsync(402, "blank-mail", "   ");
        await InsertUserAsync(501, "solo", "solo@example.com");

        await _dbContext.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task LowestUserIdKeepsUsername_WhenUsernamesDifferOnlyInCase()
    {
        // Act
        string username = await GetUsernameAsync(101);

        // Assert
        username.ShouldBe("jon");
    }

    [Fact]
    public async Task OtherUsersTakeFirstFreeNumber_InUserIdOrder_SkippingTakenUsernames()
    {
        // Act
        string second = await GetUsernameAsync(102);
        string third = await GetUsernameAsync(103);
        string alreadyNumbered = await GetUsernameAsync(104);

        // Assert
        second.ShouldBe("JON3");
        third.ShouldBe("Jon4");
        alreadyNumbered.ShouldBe("jon2");
    }

    [Fact]
    public async Task ShortensUsername_WhenNumberedUsernameWouldExceedMaxLength()
    {
        // Act
        string kept = await GetUsernameAsync(201);
        string renamed = await GetUsernameAsync(202);

        // Assert
        kept.ShouldBe(LongName);
        renamed.ShouldBe(new string('A', MaxUsernameLength - 1) + "3");
    }

    [Fact]
    public async Task LowestUserIdKeepsEmail_AndOthersLoseIt_WhenEmailsDifferOnlyInCase()
    {
        // Act
        string? kept = await GetEmailAsync(301);
        string? cleared = await GetEmailAsync(302);

        // Assert
        kept.ShouldBe("anna@example.com");
        cleared.ShouldBeNull();
    }

    [Fact]
    public async Task ClearsBlankEmails()
    {
        // Act
        string? empty = await GetEmailAsync(401);
        string? blank = await GetEmailAsync(402);

        // Assert
        empty.ShouldBeNull();
        blank.ShouldBeNull();
    }

    [Fact]
    public async Task LeavesUniqueUsernameAndEmailUnchanged()
    {
        // Act
        string username = await GetUsernameAsync(501);
        string? email = await GetEmailAsync(501);

        // Assert
        username.ShouldBe("solo");
        email.ShouldBe("solo@example.com");
    }

    [Fact]
    public async Task RefusesUsername_ThatDiffersOnlyInCase()
    {
        // Act
        SqlException exception = await Should.ThrowAsync<SqlException>(() => InsertUserAsync(601, "SOLO", null));

        // Assert
        exception.Number.ShouldBe(2601);
        exception.Message.ShouldContain("IX_Users_Username_Unique");
    }

    [Fact]
    public async Task RefusesEmail_ThatDiffersOnlyInCase()
    {
        // Act
        SqlException exception = await Should.ThrowAsync<SqlException>(() => InsertUserAsync(601, "solo-again", "SOLO@example.com"));

        // Assert
        exception.Number.ShouldBe(2601);
        exception.Message.ShouldContain("IX_Users_Email_Unique");
    }

    [Fact]
    public async Task AllowsManyUsersWithoutEmail()
    {
        // Act
        await InsertUserAsync(601, "no-mail-1", null);
        await InsertUserAsync(602, "no-mail-2", null);

        // Assert
        int count = await _dbContext.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM dbo.Users WHERE Email IS NULL")
            .SingleAsync(TestContext.Current.CancellationToken);
        count.ShouldBeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task KeepsForeignKeysToUsers_WithTheirDeleteActions()
    {
        // Act
        List<string> keys = await _dbContext.Database
            .SqlQuery<string>(
                $"""
                SELECT CONCAT(name COLLATE DATABASE_DEFAULT, ':', delete_referential_action_desc COLLATE DATABASE_DEFAULT, ':', is_not_trusted) AS Value
                FROM sys.foreign_keys
                WHERE referenced_object_id = OBJECT_ID('dbo.Users')
                ORDER BY name
                """)
            .ToListAsync(TestContext.Current.CancellationToken);

        // Assert
        keys.ShouldBe(["FK_AthleteClaims_Users:SET_NULL:0", "FK_ClubAdmins_Users:SET_NULL:0", "FK_PasswordResetLinks_Users:CASCADE:0", "FK_UserRoles_Users:CASCADE:0"]);
    }

    [Fact]
    public async Task RestoresUserIdIndexAndKeepsRenamedUsernames_WhenRolledBack()
    {
        // Act
        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);

        // Assert
        List<string> indexes = await _dbContext.Database
            .SqlQuery<string>($"SELECT name AS Value FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Users') AND name LIKE 'IX_Users_%' ORDER BY name")
            .ToListAsync(TestContext.Current.CancellationToken);
        indexes.ShouldBe(["IX_Users_UsernameUnique"]);
        (await GetUsernameAsync(102)).ShouldBe("JON3");
    }

    private async Task InsertUserAsync(int userId, string username, string? email)
    {
        await _dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT Users ON;
            INSERT INTO Users (UserId, Username, Password, Email) VALUES ({userId}, {username}, 'secret', {email});
            SET IDENTITY_INSERT Users OFF;
            """);
    }

    private Task<string> GetUsernameAsync(int userId) =>
        _dbContext.Database
            .SqlQuery<string>($"SELECT Username AS Value FROM dbo.Users WHERE UserId = {userId}")
            .SingleAsync(TestContext.Current.CancellationToken);

    private async Task<string?> GetEmailAsync(int userId) =>
        await _dbContext.Database
            .SqlQuery<string?>($"SELECT Email AS Value FROM dbo.Users WHERE UserId = {userId}")
            .SingleAsync(TestContext.Current.CancellationToken);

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
}
