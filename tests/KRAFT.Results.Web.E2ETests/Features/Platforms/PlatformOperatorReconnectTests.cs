using System.Text.RegularExpressions;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Platforms;

// Nobody stands at a venue screen to press a button, so the operator screen has to come back by itself when its connection drops.
public sealed class PlatformOperatorReconnectTests(PlaywrightFixture fixture)
{
    private const string ConnectionLostNotice = "Samband rofið. Ekkert skráist fyrr en það kemst aftur á. Reyni aftur sjálfkrafa.";

    private static readonly LocatorAssertionsToBeVisibleOptions VisibleTimeout = new() { Timeout = PageConstants.DefaultTimeoutMs };

    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task ShortDrop_ShowsNotice_AndRecoversWithoutReload()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        CircuitConnection connection = await OpenOperatorScreenAsync(page);
        Action release = await connection.HoldReconnectAsync();

        // Act
        await connection.DropAsync();

        // Assert
        await ExpectDisconnectedAsync(page);
        await Expect(page.GetByText(ConnectionLostNotice)).ToBeVisibleAsync(VisibleTimeout);

        release();
        await ExpectSettledAsync(page);
        await Expect(page.GetByText(ConnectionLostNotice)).ToBeHiddenAsync();
        (await IsSameDocumentAsync(page)).ShouldBeTrue();
        await ExpectLinkToMeetPageToWorkAsync(page);
    }

    [Fact]
    public async Task ForgottenCircuit_ReloadsByItself()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        CircuitConnection connection = await OpenOperatorScreenAsync(page);
        await connection.ForgetCircuitAsync();
        Action release = await connection.HoldReconnectAsync();

        // Act
        await connection.DropAsync();

        // Assert
        await ExpectDisconnectedAsync(page);

        release();
        await ExpectReloadedAsync(page);
        await ExpectLinkToMeetPageToWorkAsync(page);
    }

    [Fact]
    public async Task LongDrop_WithCircuitKept_RetriesUntilBack_WithoutReload()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.Clock.InstallAsync();
        CircuitConnection connection = await OpenOperatorScreenAsync(page);
        await connection.BlockReconnectAsync();

        // Act
        await connection.DropAsync();
        await RunClockUntilReconnectFailedAsync(page);

        // Assert
        await ExpectDisconnectedAsync(page);

        await connection.AllowReconnectAsync();
        await RunClockThroughRetryAsync(page);
        await ExpectSettledAsync(page);
        (await IsSameDocumentAsync(page)).ShouldBeTrue();
        await ExpectLinkToMeetPageToWorkAsync(page);
    }

    [Fact]
    public async Task LongDrop_WithCircuitForgotten_RetriesUntilReached_ThenReloads()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.Clock.InstallAsync();
        CircuitConnection connection = await OpenOperatorScreenAsync(page);
        await connection.ForgetCircuitAsync();
        await connection.BlockReconnectAsync();

        // Act
        await connection.DropAsync();
        await RunClockUntilReconnectFailedAsync(page);

        // Assert
        await ExpectDisconnectedAsync(page);

        await connection.AllowReconnectAsync();
        await RunClockThroughRetryAsync(page);
        await ExpectReloadedAsync(page);
        await ExpectLinkToMeetPageToWorkAsync(page);
    }

    // The notice also shows until the platform's feed first answers, so the screen is settled once it is gone.
    private static async Task ExpectSettledAsync(IPage page)
    {
        await Expect(page.Locator(".op-root")).ToBeVisibleAsync(VisibleTimeout);
        await Expect(page.Locator(".op-root[data-circuit-off]"))
            .ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(".op-off"))
            .ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    private static async Task ExpectDisconnectedAsync(IPage page)
    {
        await Expect(page.Locator(".op-root[data-circuit-off]"))
            .ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        string? dialogOpen = await page.Locator("#components-reconnect-modal").GetAttributeAsync("open");
        dialogOpen.ShouldBeNull();
    }

    // The mark set before the connection was cut is gone once the document has been replaced.
    private static async Task ExpectReloadedAsync(IPage page)
    {
        await page.WaitForFunctionAsync(
            "() => window.__sameDocument === undefined",
            null,
            new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await InteractivePage.WaitForMarkerAsync(page);
        await ExpectSettledAsync(page);
        await MarkDocumentAsync(page);
    }

    // Only a live page navigates inside its document.
    private static async Task ExpectLinkToMeetPageToWorkAsync(IPage page)
    {
        await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Mótssíða" }).ClickAsync();

        await Expect(page.Locator("h1#meet-title")).ToBeVisibleAsync(VisibleTimeout);
        await Expect(page).ToHaveURLAsync(
            new Regex($"/meets/{TestDataSeeder.SeededMeetSlug}$"),
            new PageAssertionsToHaveURLOptions { Timeout = PageConstants.DefaultTimeoutMs });
        (await IsSameDocumentAsync(page)).ShouldBeTrue();
    }

    private static async Task MarkDocumentAsync(IPage page) => await page.EvaluateAsync("() => window.__sameDocument = true");

    private static Task<bool> IsSameDocumentAsync(IPage page) => page.EvaluateAsync<bool>("() => window.__sameDocument === true");

    // Blazor waits between its attempts before it reports "failed", so the browser's clock is moved past those waits.
    private static async Task RunClockUntilReconnectFailedAsync(IPage page)
    {
        for (int step = 0; step < 40; step++)
        {
            await page.Clock.RunForAsync(30_000);
            if (await page.EvaluateAsync<bool>("() => window.__reconnectFailed === true"))
            {
                return;
            }
        }

        Assert.Fail("Blazor did not report that reconnecting had failed.");
    }

    // Longer than the longest wait between the page's own retries.
    private static Task RunClockThroughRetryAsync(IPage page) => page.Clock.RunForAsync(12_000);

    private async Task<CircuitConnection> OpenOperatorScreenAsync(IPage page)
    {
        await page.SetViewportSizeAsync(1280, 900);
        await _fixture.LoginAsync(page);
        CircuitConnection connection = await CircuitConnection.RouteAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetSlug}/platforms/1");
        await ExpectSettledAsync(page);
        await MarkDocumentAsync(page);
        await page.EvaluateAsync(
            """
            () => document.getElementById('components-reconnect-modal').addEventListener(
                'components-reconnect-state-changed',
                event => { if (event.detail.state === 'failed') { window.__reconnectFailed = true; } })
            """);
        return connection;
    }
}
