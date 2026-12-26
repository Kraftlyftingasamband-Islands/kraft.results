using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace KRAFT.Results.WebApi.IntegrationTests.Collections;

[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is composed from compile-time constants (BaseSeedSql, local consts) and a GUID-derived database name containing only hex characters")]
public sealed class CollectionFixture : IAsyncLifetime
{
    private readonly SqlServerFixture _sqlServer;
    private readonly ConcurrentBag<WebApplicationFactory<Program>> _childFactories = [];
    private string _databaseConnectionString = string.Empty;

    public CollectionFixture(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    public IntegrationTestFactory? Factory { get; private set; }

    public int ChildFactoryCount => _childFactories.Count;

    public HttpClient CreateAuthorizedHttpClient()
    {
        WebApplicationFactory<Program> childFactory = Factory!.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddAuthentication(TestAuthHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                    TestAuthHandler.SchemeName, options => { });
            });
        });

        _childFactories.Add(childFactory);
        return childFactory.CreateClient();
    }

    public HttpClient CreateNoNameClaimHttpClient()
    {
        WebApplicationFactory<Program> childFactory = Factory!.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddAuthentication(TestNoNameClaimAuthHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestNoNameClaimAuthHandler>(
                    TestNoNameClaimAuthHandler.SchemeName, options => { });
            });
        });

        _childFactories.Add(childFactory);
        return childFactory.CreateClient();
    }

    public HttpClient CreateNonAdminAuthorizedHttpClient()
    {
        WebApplicationFactory<Program> childFactory = Factory!.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddAuthentication(TestNonAdminAuthHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestNonAdminAuthHandler>(
                    TestNonAdminAuthHandler.SchemeName, options => { });
            });
        });

        _childFactories.Add(childFactory);
        return childFactory.CreateClient();
    }

    public HttpClient CreateClientWithProductionLoginLimits()
    {
        WebApplicationFactory<Program> childFactory = Factory!.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:Auth:PermitLimit", "5");
            builder.UseSetting("RateLimiting:AuthAddress:PermitLimit", "30");

            // docker-compose.yml sets ASPNETCORE_FORWARDEDHEADERS_ENABLED on the API container.
            builder.UseSetting("FORWARDEDHEADERS_ENABLED", "true");
        });

        _childFactories.Add(childFactory);
        return childFactory.CreateClient();
    }

    public HttpClient CreateClientWithUnreachableDatabase()
    {
        WebApplicationFactory<Program> childFactory = Factory!.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                // Startup migrations need the real database, so only the health check gets the unreachable one.
                services.Configure<HealthCheckServiceOptions>(options =>
                {
                    HealthCheckRegistration databaseCheck = options.Registrations.Single(
                        r => r.Name == nameof(ResultsDbContext));
                    options.Registrations.Remove(databaseCheck);
                    options.Registrations.Add(new HealthCheckRegistration(
                        databaseCheck.Name,
                        serviceProvider => databaseCheck.Factory(new UnreachableDatabaseServiceProvider(serviceProvider)),
                        databaseCheck.FailureStatus,
                        databaseCheck.Tags,
                        databaseCheck.Timeout));
                });
            });
        });

        _childFactories.Add(childFactory);
        return childFactory.CreateClient();
    }

    public HttpClient CreateClientWithProductionRegisterLimit()
    {
        WebApplicationFactory<Program> childFactory = Factory!.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:Register:PermitLimit", "20");

            // docker-compose.yml sets ASPNETCORE_FORWARDEDHEADERS_ENABLED on the API container.
            builder.UseSetting("FORWARDEDHEADERS_ENABLED", "true");
        });

        _childFactories.Add(childFactory);
        return childFactory.CreateClient();
    }

    public async Task ExecuteSqlAsync(FormattableString sql)
    {
        await using AsyncServiceScope scope = Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        await dbContext.Database.ExecuteSqlAsync(sql);
    }

    public async Task<List<T>> SqlQueryAsync<T>(FormattableString sql)
    {
        await using AsyncServiceScope scope = Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await dbContext.Database.SqlQuery<T>(sql).ToListAsync();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (WebApplicationFactory<Program> childFactory in _childFactories)
        {
            await childFactory.DisposeAsync();
        }

        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }
    }

    public async ValueTask InitializeAsync()
    {
        string masterConnectionString = new SqlConnectionStringBuilder(_sqlServer.ConnectionString)
        {
            InitialCatalog = "master",
        }.ConnectionString;

        string databaseName = $"kraft_test_{Guid.NewGuid():N}";

        await using (SqlConnection masterConnection = new(masterConnectionString))
        {
            await masterConnection.OpenAsync();

            await using SqlCommand createCommand = new($"CREATE DATABASE [{databaseName}]", masterConnection);
            await createCommand.ExecuteNonQueryAsync();
        }

        _databaseConnectionString = new SqlConnectionStringBuilder(_sqlServer.ConnectionString)
        {
            InitialCatalog = databaseName,
        }.ConnectionString;

        DbContextOptions<ResultsDbContext> options = new DbContextOptionsBuilder<ResultsDbContext>()
            .UseSqlServer(_databaseConnectionString)
            .Options;

        await using ResultsDbContext dbContext = new(options);

        await dbContext.Database.MigrateAsync();

        await SeedBaseDataAsync(dbContext);

        Factory = new IntegrationTestFactory(_databaseConnectionString);
    }

    // internal: RecordComputationChannel is internal, so the return type cannot be public
    internal (HttpClient Client, RecordComputationChannel Channel) CreateAuthorizedHttpClientWithRecordComputation()
    {
        WebApplicationFactory<Program> childFactory = CreateAuthorizedFactoryWithRecordComputation();
        RecordComputationChannel channel = childFactory.Services.GetRequiredService<RecordComputationChannel>();
        return (childFactory.CreateClient(), channel);
    }

    internal WebApplicationFactory<Program> CreateAuthorizedFactoryWithRecordComputation()
    {
        WebApplicationFactory<Program> childFactory = Factory!.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddAuthentication(TestAuthHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                    TestAuthHandler.SchemeName, options => { });

                ServiceDescriptor discardingReader = services.Single(
                    d => d.ServiceType == typeof(IHostedService)
                        && d.ImplementationType == typeof(DiscardingRecordComputationReader));
                services.Remove(discardingReader);
                services.AddHostedService<RecordComputationWorker>();
            });
        });

        _childFactories.Add(childFactory);
        return childFactory;
    }

    private static async Task SeedBaseDataAsync(ResultsDbContext dbContext)
    {
        await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedUsersAndRoles());
        await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedClub());
        await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedAthlete());
        await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SetAthleteClubSql());
        await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedAgeCategories());
        await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedWeightCategories());
        await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedEras());
        await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedEraWeightCategories());
        await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedMeet());
        await dbContext.Database.ExecuteSqlRawAsync(BaseSeedSql.SeedBaseParticipations());
    }

    private sealed class UnreachableDatabaseServiceProvider(IServiceProvider inner) : IServiceProvider
    {
        private const string UnreachableConnectionString = "Server=127.0.0.1,1;Connect Timeout=1;TrustServerCertificate=True";

        public object? GetService(Type serviceType)
        {
            if (serviceType != typeof(ResultsDbContext))
            {
                return inner.GetService(serviceType);
            }

            DbContextOptions<ResultsDbContext> options = new DbContextOptionsBuilder<ResultsDbContext>()
                .UseSqlServer(UnreachableConnectionString)
                .Options;

            return new ResultsDbContext(options);
        }
    }
}
