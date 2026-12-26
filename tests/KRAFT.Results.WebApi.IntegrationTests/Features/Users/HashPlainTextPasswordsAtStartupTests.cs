using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants and a GUID-derived database name containing only hex characters")]
public sealed class HashPlainTextPasswordsAtStartupTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private const string PlainTextUsername = "plaintextuser";
    private const string PlainTextPassword = "plain.text-password";
    private const string ShortPlainTextUsername = "shortplaintextuser";
    private const string ShortPlainTextPassword = "short";
    private const string HashedUsername = "hasheduser";
    private const string BlankUsername = "blankuser";
    private const string SeededModifiedBy = "seed";

    private static readonly DateTime SeededModifiedOn = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Unspecified);

    private readonly string _databaseName = $"kraft_test_{Guid.NewGuid():N}";
    private readonly string _hashedPassword = Password.Hash("hashed-password").FromResult().Value;
    private string _connectionString = string.Empty;
    private IntegrationTestFactory _factory = null!;
    private HttpClient _httpClient = null!;

    public async ValueTask InitializeAsync()
    {
        await ExecuteAsync(MasterConnectionString(), $"CREATE DATABASE [{_databaseName}]");

        _connectionString = new SqlConnectionStringBuilder(sqlServer.ConnectionString)
        {
            InitialCatalog = _databaseName,
        }.ConnectionString;

        await using (ResultsDbContext dbContext = new(new DbContextOptionsBuilder<ResultsDbContext>()
            .UseSqlServer(_connectionString)
            .Options))
        {
            await dbContext.Database.MigrateAsync();
        }

        await InsertUserAsync(PlainTextUsername, PlainTextPassword);
        await InsertUserAsync(ShortPlainTextUsername, ShortPlainTextPassword);
        await InsertUserAsync(HashedUsername, _hashedPassword);
        await InsertUserAsync(BlankUsername, string.Empty);

        _factory = new IntegrationTestFactory(_connectionString);
        _httpClient = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _httpClient.Dispose();
        await _factory.DisposeAsync();
        SqlConnection.ClearAllPools();
        await ExecuteAsync(MasterConnectionString(), $"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
    }

    [Fact]
    public async Task ReplacesPlainTextPasswordWithItsHash_WhenApiStarts()
    {
        // Act
        StoredUser stored = await ReadUserAsync(PlainTextUsername);

        // Assert
        Password password = Password.Parse(stored.Password);
        password.IsHashed.ShouldBeTrue();
        password.Verify(PlainTextPassword).ShouldBeTrue();
    }

    [Fact]
    public async Task ReplacesShortPlainTextPasswordWithItsHash_WhenApiStarts()
    {
        // Act
        StoredUser stored = await ReadUserAsync(ShortPlainTextUsername);

        // Assert
        Password password = Password.Parse(stored.Password);
        password.IsHashed.ShouldBeTrue();
        password.Verify(ShortPlainTextPassword).ShouldBeTrue();
    }

    [Fact]
    public async Task ReturnsOk_WhenPlainTextUserLogsInAfterApiStarts()
    {
        // Arrange
        LoginCommand command = new(PlainTextUsername, PlainTextPassword);

        // Act
        HttpResponseMessage response = await _httpClient.PostAsJsonAsync("/users/login", command, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task LeavesHashedPasswordUnchanged_WhenApiStarts()
    {
        // Act
        StoredUser stored = await ReadUserAsync(HashedUsername);

        // Assert
        stored.Password.ShouldBe(_hashedPassword);
    }

    [Fact]
    public async Task LeavesBlankPasswordUnchanged_WhenApiStarts()
    {
        // Act
        StoredUser stored = await ReadUserAsync(BlankUsername);

        // Assert
        stored.Password.ShouldBeEmpty();
    }

    [Fact]
    public async Task LeavesModifiedOnAndModifiedByUnchanged_WhenApiHashesPassword()
    {
        // Act
        StoredUser stored = await ReadUserAsync(PlainTextUsername);

        // Assert
        stored.ModifiedOn.ShouldBe(SeededModifiedOn);
        stored.ModifiedBy.ShouldBe(SeededModifiedBy);
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync();
        await using SqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private string MasterConnectionString() =>
        new SqlConnectionStringBuilder(sqlServer.ConnectionString)
        {
            InitialCatalog = "master",
        }.ConnectionString;

    private async Task InsertUserAsync(string username, string password)
    {
        await using SqlConnection connection = new(_connectionString);
        await connection.OpenAsync();
        await using SqlCommand command = new(
            "INSERT INTO dbo.Users (Username, Password, Email, ModifiedOn, ModifiedBy) VALUES (@username, @password, @email, @modifiedOn, @modifiedBy)",
            connection);
        command.Parameters.AddWithValue("@username", username);
        command.Parameters.AddWithValue("@password", password);
        command.Parameters.AddWithValue("@email", $"{username}@email.com");
        command.Parameters.AddWithValue("@modifiedOn", SeededModifiedOn);
        command.Parameters.AddWithValue("@modifiedBy", SeededModifiedBy);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<StoredUser> ReadUserAsync(string username)
    {
        await using SqlConnection connection = new(_connectionString);
        await connection.OpenAsync();
        await using SqlCommand command = new(
            "SELECT Password, ModifiedOn, ModifiedBy FROM dbo.Users WHERE Username = @username",
            connection);
        command.Parameters.AddWithValue("@username", username);
        await using SqlDataReader reader = await command.ExecuteReaderAsync();
        (await reader.ReadAsync()).ShouldBeTrue();
        return new StoredUser(reader.GetString(0), reader.GetDateTime(1), reader.GetString(2));
    }

    private sealed record StoredUser(string Password, DateTime ModifiedOn, string ModifiedBy);
}
