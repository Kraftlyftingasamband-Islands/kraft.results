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
        (await ReconnectingPage.IsSameDocumentAsync(page)).ShouldBeTrue();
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
        await ReconnectingPage.RunClockUntilReconnectFailedAsync(page);

        // Assert
        await ExpectDisconnectedAsync(page);

        await connection.AllowReconnectAsync();
        await ReconnectingPage.RunClockThroughRetryAsync(page);
        await ExpectSettledAsync(page);
        (await ReconnectingPage.IsSameDocumentAsync(page)).ShouldBeTrue();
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
        await ReconnectingPage.RunClockUntilReconnectFailedAsync(page);

        // Assert
        await ExpectDisconnectedAsync(page);

        await connection.AllowReconnectAsync();
        await ReconnectingPage.RunClockThroughRetryAsync(page);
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

    private static async Task ExpectReloadedAsync(IPage page)
    {
        await ReconnectingPage.WaitForNewDocumentAsync(page);
        await ExpectSettledAsync(page);
        await ReconnectingPage.MarkDocumentAsync(page);
    }

    // Only a live page navigates inside its document.
    private static async Task ExpectLinkToMeetPageToWorkAsync(IPage page)
    {
        await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Mótssíða" }).ClickAsync();

        await Expect(page.Locator("h1#meet-title")).ToBeVisibleAsync(VisibleTimeout);
        await Expect(page).ToHaveURLAsync(
            new Regex($"/meets/{TestDataSeeder.SeededMeetSlug}$"),
            new PageAssertionsToHaveURLOptions { Timeout = PageConstants.DefaultTimeoutMs });
        (await ReconnectingPage.IsSameDocumentAsync(page)).ShouldBeTrue();
    }

    private async Task<CircuitConnection> OpenOperatorScreenAsync(IPage page)
    {
        await page.SetViewportSizeAsync(1280, 900);
        await _fixture.LoginAsync(page);
        CircuitConnection connection = await CircuitConnection.RouteAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetSlug}/platforms/1");
        await ExpectSettledAsync(page);
        await ReconnectingPage.MarkDocumentAsync(page);
        await ReconnectingPage.ListenForReconnectFailedAsync(page);
        return connection;
    }
}
