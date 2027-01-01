using System.Globalization;

using KRAFT.Results.Web;
using KRAFT.Results.Web.Client.Features.Auth;
using KRAFT.Results.Web.Client.Features.Displays;
using KRAFT.Results.Web.Client.Features.Meets;
using KRAFT.Results.Web.Components;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

CultureInfo.DefaultThreadCurrentCulture = new CultureInfo("is-IS");
CultureInfo.DefaultThreadCurrentUICulture = new CultureInfo("is-IS");

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()

    // Prerendered state (DataLoader keeps up to 400 KB of JSON) is sent back over the circuit;
    // past the 32 KB default the page silently stays non-interactive.
    .AddHubOptions(options => options.MaximumReceiveMessageSize = 1024 * 1024)
    .AddInteractiveWebAssemblyComponents()
    .RegisterPersistentService<VisitorAddress>(RenderMode.InteractiveServer);

builder.Services.AddAuthentication();
builder.Services.AddAuthServices();
builder.Services.AddScoped<VisitorAddress>();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, BlazorAuthorizationMiddlewareResultHandler>();

Uri apiBaseAddress = builder.Configuration.GetValue<Uri>("API:BaseAddress")
    ?? throw new InvalidOperationException("No API base address");

// One feed for every circuit, so many viewers of a meet share one API stream and one read per change. Its client is
// made here, not by IHttpClientFactory, whose default resilience handler would end the long-lived stream, and it
// carries no user's token.
builder.Services.AddSingleton(services =>
{
    HttpClientHandler httpHandler = new() { CheckCertificateRevocationList = true };
    if (!builder.Environment.IsProduction())
    {
#pragma warning disable S4830 // Server certificates should be verified during SSL/TLS connections
        httpHandler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
#pragma warning restore S4830
    }

    HttpClient visitorClient = new(httpHandler)
    {
        BaseAddress = apiBaseAddress,
        Timeout = TimeSpan.FromSeconds(30),
    };

    return new LiveMeetFeed(visitorClient, services.GetRequiredService<TimeProvider>());
});

// One feed for every display, so all screens of a platform share one API stream. Like the meet feed's, its client is
// made here, carries no user's token, and is not IHttpClientFactory's, whose handlers would end the stream and log the
// request URI, which holds the display key.
builder.Services.AddSingleton(services =>
{
    HttpClientHandler httpHandler = new() { CheckCertificateRevocationList = true };
    if (!builder.Environment.IsProduction())
    {
#pragma warning disable S4830 // Server certificates should be verified during SSL/TLS connections
        httpHandler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
#pragma warning restore S4830
    }

    HttpClient displayClient = new(httpHandler)
    {
        BaseAddress = apiBaseAddress,
        Timeout = TimeSpan.FromSeconds(30),
    };

    return new DisplayFeed(displayClient, services.GetRequiredService<TimeProvider>());
});

builder.Services.AddScoped(services =>
{
    TokenStorageService tokenStorage = services.GetRequiredService<TokenStorageService>();
    JwtAuthenticationStateProvider authStateProvider = services.GetRequiredService<JwtAuthenticationStateProvider>();
    NavigationManager navigationManager = services.GetRequiredService<NavigationManager>();

    HttpClientHandler httpHandler = new();
    if (!builder.Environment.IsProduction())
    {
#pragma warning disable S4830 // Server certificates should be verified during SSL/TLS connections
        httpHandler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
#pragma warning restore S4830
    }

    // Innermost, so that reading the token from the browser does not use up the limit.
    RequestTimeoutMessageHandler timeoutHandler = new(TimeSpan.FromSeconds(30), services.GetRequiredService<TimeProvider>())
    {
        InnerHandler = httpHandler,
    };

    VisitorAddressMessageHandler visitorAddressHandler = new(services.GetRequiredService<VisitorAddress>())
    {
        InnerHandler = timeoutHandler,
    };

    AuthorizationMessageHandler handler = new(tokenStorage, authStateProvider, navigationManager, apiBaseAddress)
    {
        InnerHandler = visitorAddressHandler,
    };

    return new HttpClient(handler)
    {
        BaseAddress = apiBaseAddress,
        Timeout = Timeout.InfiniteTimeSpan,
    };
});

WebApplication app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);

    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
    app.UseHttpsRedirection();
}

// A display's link holds its key: kept out of search engines and out of the Referer of any request the page makes.
app.Use(static (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/displays", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.Headers["X-Robots-Tag"] = "noindex";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
    }

    return next(context);
});

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.UseLegacyRedirects();

app.UseAntiforgery();

app.MapHealthChecks("/healthz");
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(KRAFT.Results.Web.Client._Imports).Assembly);

await app.RunAsync();
