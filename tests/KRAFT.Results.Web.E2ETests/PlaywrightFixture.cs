using System.Diagnostics.CodeAnalysis;

using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

using Xunit.Sdk;
using Xunit.v3;

using static Microsoft.Playwright.Assertions;

[assembly: AssemblyFixture(typeof(KRAFT.Results.Web.E2ETests.PlaywrightFixture))]
[assembly: Parallelization(Mode = ParallelMode.None)]

namespace KRAFT.Results.Web.E2ETests;

public sealed class PlaywrightFixture : IAsyncLifetime
{
    private DistributedApplication? _app;
    private ApiProxy? _apiProxy;
    private IPlaywright? _playwright;
    private IBrowser? _browser;

    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "BaseUrl is used for string concatenation in tests")]
    public string BaseUrl { get; private set; } = string.Empty;

    // The API's address, for tests that make their own data through its endpoints.
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Used as the base address of an HttpClient")]
    public string ApiBaseUrl { get; private set; } = string.Empty;

    // Between the web host and the API, for tests that hold back an answer.
    public ApiProxy ApiProxy => _apiProxy ?? throw new InvalidOperationException("The API proxy is not started.");

    public async Task<(IBrowserContext Context, IPage Page)> NewPageAsync()
    {
        IBrowser browser = _browser ?? throw new InvalidOperationException("Browser not initialized.");
        IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = true,
        });
        IPage page = await context.NewPageAsync();
        return (context, page);
    }

    public Task LoginAsync(IPage page) => LoginAsync(page, "testuser", "testuser");

    public async Task LoginAsync(IPage page, string username, string password)
    {
        await page.GotoAsync($"{BaseUrl}/login");
        ILocator usernameInput = page.Locator("#username");
        await Expect(usernameInput).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        await page.WaitForFunctionAsync(
            "() => window.Blazor !== undefined && window.Blazor !== null",
            null,
            new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });

        ILocator passwordInput = page.Locator("#password");
        ILocator submitButton = page.Locator("button[type='submit']");

        // Blazor Server may re-render after circuit connects, clearing filled values
        // or not yet have event handlers attached. Retry fill-and-submit if the page
        // stays on /login.
        int maxAttempts = 3;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            await usernameInput.FillAsync(username);
            await passwordInput.FillAsync(password);
            await submitButton.ClickAsync();

            try
            {
                int timeout = attempt < maxAttempts ? 10_000 : PageConstants.DefaultTimeoutMs;
                await page.WaitForFunctionAsync(
                    "() => !window.location.href.toLowerCase().includes('/login')",
                    null,
                    new PageWaitForFunctionOptions { Timeout = timeout });
                return;
            }
            catch (TimeoutException) when (attempt < maxAttempts)
            {
                // Login didn't navigate — form was likely not interactive yet. Retry.
            }
        }
    }

    public async ValueTask InitializeAsync()
    {
        string[] args =
        [
            "--Parameters:sql-password=E2eTest_Password1!",
            "--SqlServer:DataVolume=kraft-data-e2etest",
            "--SqlServer:ContainerName=kraft-sql-e2etest",
            "--SqlServer:Port=11433",
            "--SqlServer:Persistent=false",
            "--RateLimiting:Auth:PermitLimit=1000",
            "--RateLimiting:AuthAddress:PermitLimit=1000",
            "--RateLimiting:Register:PermitLimit=1000",
            "--BackfillJob:Enabled=false",
        ];

        IDistributedApplicationTestingBuilder builder =
            await DistributedApplicationTestingBuilder.CreateAsync<Projects.KRAFT_Results_AppHost>(args);

        _apiProxy = await ApiProxy.StartAsync();
        EndpointReference apiEndpoint = builder.CreateResourceBuilder<IResourceWithEndpoints>("api").GetEndpoint("http");
        builder.CreateResourceBuilder<IResourceWithEnvironment>("web").WithEnvironment(context =>
        {
            _apiProxy.SetTarget(new Uri(apiEndpoint.Url));
            context.EnvironmentVariables["API__BaseAddress"] = _apiProxy.BaseAddress.ToString();
        });

        _app = await builder.BuildAsync();

        await _app.StartAsync();

        Aspire.Hosting.ApplicationModel.ResourceNotificationService notificationService =
            _app.Services.GetRequiredService<Aspire.Hosting.ApplicationModel.ResourceNotificationService>();
        using CancellationTokenSource cts = new(TimeSpan.FromMinutes(2));
        try
        {
            await notificationService.WaitForResourceHealthyAsync("api", cts.Token);
            await notificationService.WaitForResourceHealthyAsync("web", cts.Token);
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException(
                "The 'api' or 'web' resource did not become healthy within 2 minutes. " +
                "Verify that Docker is running and the AppHost can start all resources.");
        }

        string? connectionString = await _app.GetConnectionStringAsync("kraft-db");
        if (connectionString is not null)
        {
            if (!connectionString.Contains("TrustServerCertificate", StringComparison.OrdinalIgnoreCase))
            {
                connectionString += ";TrustServerCertificate=True";
            }

            string apiBaseUrl = _app.GetEndpoint("api").ToString().TrimEnd('/');
            await TestDataSeeder.SeedAsync(connectionString, apiBaseUrl);
        }

        BaseUrl = _app.GetEndpoint("web").ToString().TrimEnd('/');
        ApiBaseUrl = _app.GetEndpoint("api").ToString().TrimEnd('/');

        using HttpClientHandler warmupHandler = new()
        {
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };

#pragma warning disable CA5400 // Cert revocation check not needed in E2E tests
        using HttpClient warmupClient = new(warmupHandler, disposeHandler: false);
#pragma warning restore CA5400

        using CancellationTokenSource warmupCts = new(TimeSpan.FromSeconds(30));
        while (!warmupCts.Token.IsCancellationRequested)
        {
            try
            {
                HttpResponseMessage response = await warmupClient.GetAsync(BaseUrl, warmupCts.Token);
                string body = await response.Content.ReadAsStringAsync(warmupCts.Token);
                if (response.IsSuccessStatusCode && body.Contains("KRAFT", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
            }
            catch (HttpRequestException)
            {
                // App not ready yet
            }

            await Task.Delay(500, warmupCts.Token);
        }

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true,
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        if (_playwright is not null)
        {
            _playwright.Dispose();
        }

        if (_app is not null)
        {
            await _app.DisposeAsync();
        }

        if (_apiProxy is not null)
        {
            await _apiProxy.DisposeAsync();
        }
    }
}
