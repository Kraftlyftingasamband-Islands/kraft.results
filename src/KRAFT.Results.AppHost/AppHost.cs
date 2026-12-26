using System.Net.Sockets;

using Aspire.Hosting.Dotnet;

using Microsoft.Extensions.Configuration;

IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

// Aspire will automatically populate the sql-password in user secrets
string sqlPassword = builder.Configuration.GetValue<string>("Parameters:sql-password")
    ?? throw new InvalidOperationException("No SQL password found");

string dataVolume = builder.Configuration.GetValue<string>("SqlServer:DataVolume") ?? "kraft-data";
string containerName = builder.Configuration.GetValue<string>("SqlServer:ContainerName") ?? "kraft-sql";
int sqlPort = builder.Configuration.GetValue<int?>("SqlServer:Port") ?? 1433;
bool persistentLifetime = builder.Configuration.GetValue<bool?>("SqlServer:Persistent") ?? true;

IResourceBuilder<SqlServerServerResource> sql = builder
    .AddSqlServer("sql")
    .WithContainerName(containerName)
    .WithEnvironment("ACCEPT_EULA", "Y")
    .WithEnvironment("MSSQL_SA_PASSWORD", sqlPassword)
    .WithDataVolume(dataVolume)
    .WithLifetime(persistentLifetime ? ContainerLifetime.Persistent : ContainerLifetime.Session)
    .WithEndpoint("tcp", endpoint =>
    {
        endpoint.TargetPort = 1433;
        endpoint.Port = sqlPort;
        endpoint.IsExternal = true;
        endpoint.Protocol = ProtocolType.Tcp;
    });

IResourceBuilder<SqlServerDatabaseResource> db = sql.AddDatabase("kraft-db");

string? rateLimitPermit = builder.Configuration.GetValue<string>("RateLimiting:Auth:PermitLimit");
string? addressRateLimitPermit = builder.Configuration.GetValue<string>("RateLimiting:AuthAddress:PermitLimit");
string? registerRateLimitPermit = builder.Configuration.GetValue<string>("RateLimiting:Register:PermitLimit");

IResourceBuilder<DotnetProjectResource> api = builder
    .AddDotnetProject("api", "../KRAFT.Results.WebApi/KRAFT.Results.WebApi.csproj")
    .WithReference(db)
    .WaitFor(db);

if (rateLimitPermit is not null)
{
    api = api.WithEnvironment("RateLimiting__Auth__PermitLimit", rateLimitPermit);
}

if (addressRateLimitPermit is not null)
{
    api = api.WithEnvironment("RateLimiting__AuthAddress__PermitLimit", addressRateLimitPermit);
}

if (registerRateLimitPermit is not null)
{
    api = api.WithEnvironment("RateLimiting__Register__PermitLimit", registerRateLimitPermit);
}

string? backfillEnabled = builder.Configuration.GetValue<string>("BackfillJob:Enabled");
if (backfillEnabled is not null)
{
    api = api.WithEnvironment("BackfillJob__Enabled", backfillEnabled);
}

builder
    .AddDotnetProject("web", "../KRAFT.Results.Web/KRAFT.Results.Web.csproj")
    .WithReference(api)
    .WaitFor(api)
    .WithExternalHttpEndpoints()
    .WithEnvironment("API__BaseAddress", api.GetEndpoint("http"));

DistributedApplication app = builder.Build();

await app.RunAsync();
