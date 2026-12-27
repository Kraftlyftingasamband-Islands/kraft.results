using System.Diagnostics;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;

using KRAFT.Results.WebApi;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features;
using KRAFT.Results.WebApi.Features.Meets.GetMeetStream;
using KRAFT.Results.WebApi.Features.Platforms.Live;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Features.Users.GetMyWaitingRequestsStream;
using KRAFT.Results.WebApi.Features.Users.Infrastructure;
using KRAFT.Results.WebApi.Features.Users.Login;
using KRAFT.Results.WebApi.Middleware;
using KRAFT.Results.WebApi.Services;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

using Scalar.AspNetCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

bool isDevelopment = builder.Environment.IsDevelopment();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, jwtOptions) =>
    {
        JwtOptions jwt = jwtOptions.Value;
        options.RequireHttpsMetadata = !isDevelopment;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddScoped<DomainEventInterceptor>();
builder.Services.AddScoped<IDomainEventPublisher, DomainEventPublisher>();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddDbContext<ResultsDbContext>((IServiceProvider serviceProvider, DbContextOptionsBuilder options) =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("kraft-db"));
    options.AddInterceptors(
        serviceProvider.GetRequiredService<DomainEventInterceptor>(),
        serviceProvider.GetRequiredService<WaitingRequestsChangeInterceptor>(),
        serviceProvider.GetRequiredService<MeetChangeInterceptor>(),
        serviceProvider.GetRequiredService<PlatformChangeInterceptor>());
});

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        Activity? activity = context.HttpContext.Features.Get<IHttpActivityFeature>()?.Activity;
        context.ProblemDetails.Instance = $"{context.HttpContext.Request.Method} {context.HttpContext.Request.Path}";
        context.ProblemDetails.Extensions.TryAdd("requestId", context.HttpContext.TraceIdentifier);
        context.ProblemDetails.Extensions.TryAdd("traceId", activity?.Id);
    };
});

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<ResultsDbContext>();

int authRateLimitPermitLimit = builder.Configuration.GetValue("RateLimiting:Auth:PermitLimit", 5);
TimeSpan authRateLimitWindow = builder.Configuration.GetValue("RateLimiting:Auth:WindowMinutes", 1) * TimeSpan.FromMinutes(1);
int authAddressRateLimitPermitLimit = builder.Configuration.GetValue("RateLimiting:AuthAddress:PermitLimit", 30);
int registerRateLimitPermitLimit = builder.Configuration.GetValue("RateLimiting:Register:PermitLimit", 20);
TimeSpan registerRateLimitWindow = builder.Configuration.GetValue("RateLimiting:Register:WindowMinutes", 60) * TimeSpan.FromMinutes(1);

builder.Services.AddSingleton(_ => new LoginAttemptLimiter(authRateLimitPermitLimit, authRateLimitWindow));

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", httpContext =>
    {
        string partitionKey = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? httpContext.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";

        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = authRateLimitPermitLimit,
            Window = authRateLimitWindow,
        });
    });
    options.AddPolicy("login-address", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = authAddressRateLimitPermitLimit,
                Window = authRateLimitWindow,
            }));
    options.AddPolicy("register", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = registerRateLimitPermitLimit,
                Window = registerRateLimitWindow,
            }));
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<IHttpContextService, HttpContextService>();
builder.Services.AddFeatures();
if (builder.Configuration.GetValue<bool?>("BackfillJob:Enabled") ?? true)
{
    builder.Services.AddHostedService<BackfillRecordsJob>();
}

WebApplication app = builder.Build();

using (IServiceScope scope = app.Services.CreateScope())
{
    ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
    await dbContext.Database.MigrateAsync();
    await dbContext.Database.ExecuteSqlRawAsync(
        "IF COL_LENGTH('dbo.Users', 'Password') IS NOT NULL AND COL_LENGTH('dbo.Users', 'Password') < 512 ALTER TABLE dbo.Users ALTER COLUMN Password nvarchar(256) NOT NULL");
    await PlainTextPasswordHasher.HashRemainingAsync(
        dbContext,
        scope.ServiceProvider.GetRequiredService<ILogger<PlainTextPasswordHasher>>(),
        CancellationToken.None);
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapHealthChecks("/healthz");

app.UseExceptionHandler();
app.UseStatusCodePages();

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapFeatureEndpoints();

await app.RunAsync();
