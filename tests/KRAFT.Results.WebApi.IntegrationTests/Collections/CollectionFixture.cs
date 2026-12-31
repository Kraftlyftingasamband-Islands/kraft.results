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

    // Every test in the collection uses these hosts, so only this fixture may dispose or reconfigure them.
    private readonly Lazy<WebApplicationFactory<Program>> _adminHost;
    private readonly Lazy<WebApplicationFactory<Program>> _nonAdminHost;
    private readonly Lazy<WebApplicationFactory<Program>> _noNameClaimHost;
    private readonly Lazy<WebApplicationFactory<Program>> _recordComputationHost;

    private string _databaseConnectionString = string.Empty;

    public CollectionFixture(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
        _adminHost = new(() => CreateChildFactory(builder =>
            builder.ConfigureServices(SignInWith<TestAuthHandler>(TestAuthHandler.SchemeName))));
        _nonAdminHost = new(() => CreateChildFactory(builder =>
            builder.ConfigureServices(SignInWith<TestNonAdminAuthHandler>(TestNonAdminAuthHandler.SchemeName))));
        _noNameClaimHost = new(() => CreateChildFactory(builder =>
            builder.ConfigureServices(SignInWith<TestNoNameClaimAuthHandler>(TestNoNameClaimAuthHandler.SchemeName))));
        _recordComputationHost = new(CreateRecordComputationHost);
    }

    public IntegrationTestFactory? Factory { get; private set; }

    public int ChildFactoryCount => _childFactories.Count;

    public HttpClient CreateAuthorizedHttpClient() => _adminHost.Value.CreateClient();

    public HttpClient CreateNoNameClaimHttpClient() => _noNameClaimHost.Value.CreateClient();

    public HttpClient CreateNonAdminAuthorizedHttpClient() => _nonAdminHost.Value.CreateClient();

    // A host of its own: the host counts login attempts, so a shared one would carry them into the next test.
    public HttpClient CreateOwnHostClientWithProductionLoginLimits()
    {
        WebApplicationFactory<Program> childFactory = CreateChildFactory(builder =>
        {
            builder.UseSetting("RateLimiting:Auth:PermitLimit", "5");
            builder.UseSetting("RateLimiting:AuthAddress:PermitLimit", "30");

            // docker-compose.yml sets ASPNETCORE_FORWARDEDHEADERS_ENABLED on the API container.
            builder.UseSetting("FORWARDEDHEADERS_ENABLED", "true");
        });

        return childFactory.CreateClient();
    }

    // A host of its own: its database health check fails, which every test that shared it would see.
    public HttpClient CreateOwnHostClientWithUnreachableDatabase()
    {
        WebApplicationFactory<Program> childFactory = CreateChildFactory(builder =>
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

        return childFactory.CreateClient();
    }

    // A host of its own: the host counts registrations, so a shared one would carry them into the next test.
    public HttpClient CreateOwnHostClientWithProductionRegisterLimit()
    {
        WebApplicationFactory<Program> childFactory = CreateChildFactory(builder =>
        {
            builder.UseSetting("RateLimiting:Register:PermitLimit", "20");

            // docker-compose.yml sets ASPNETCORE_FORWARDEDHEADERS_ENABLED on the API container.
            builder.UseSetting("FORWARDEDHEADERS_ENABLED", "true");
        });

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

    // Shared by the collection: callers may build their own host on top of it, but must not dispose it.
    internal WebApplicationFactory<Program> CreateAuthorizedFactoryWithRecordComputation() => _recordComputationHost.Value;

    private static Action<IServiceCollection> SignInWith<THandler>(string schemeName)
        where THandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        return services => services.AddAuthentication(schemeName)
            .AddScheme<AuthenticationSchemeOptions, THandler>(schemeName, options => { });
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

    private WebApplicationFactory<Program> CreateChildFactory(Action<IWebHostBuilder> configure)
    {
        WebApplicationFactory<Program> childFactory = Factory!.WithWebHostBuilder(configure);
        _childFactories.Add(childFactory);
        return childFactory;
    }

    private WebApplicationFactory<Program> CreateRecordComputationHost()
    {
        return CreateChildFactory(builder =>
        {
            builder.ConfigureServices(services =>
            {
                SignInWith<TestAuthHandler>(TestAuthHandler.SchemeName)(services);

                ServiceDescriptor discardingReader = services.Single(
                    d => d.ServiceType == typeof(IHostedService)
                        && d.ImplementationType == typeof(DiscardingRecordComputationReader));
                services.Remove(discardingReader);
                services.AddHostedService<RecordComputationWorker>();
            });
        });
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
