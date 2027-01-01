using System.Text.RegularExpressions;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Layout;

public sealed partial class ReconnectDialogTests(PlaywrightFixture fixture)
{
    private const string FirstAttemptText = "Samband rofið. Tengist aftur...";
    private const string FailedText = "Samband rofið. Reyni aftur sjálfkrafa.";
    private const string PausedText = "Hlé var gert á tengingunni.";

    private static readonly LocatorAssertionsToBeVisibleOptions VisibleTimeout = new() { Timeout = PageConstants.DefaultTimeoutMs };
    private static readonly LocatorAssertionsToBeHiddenOptions HiddenTimeout = new() { Timeout = PageConstants.DefaultTimeoutMs };

    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task ShortLoss_ShowsDialog_AndClosesItWithoutReload()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        CircuitConnection connection = await OpenMeetPageAsync(page);
        Action release = await connection.HoldReconnectAsync();

        // Act
        await connection.DropAsync();

        // Assert
        await ExpectOnlyTextAsync(page, FirstAttemptText);

        release();
        await ExpectRecoveredWithoutReloadAsync(page);
    }

    [Fact]
    public async Task LaterAttempts_ShowSecondsToNextAttempt()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        CircuitConnection connection = await OpenMeetPageAsync(page);
        await connection.BlockReconnectAsync();

        // Act
        await connection.DropAsync();

        // Assert
        await ExpectOnlyTextAsync(page, SecondsToNextAttempt());
    }

    [Fact]
    public async Task LongLoss_WithSessionKept_RecoversWithoutPressOrReload()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.Clock.InstallAsync();
        CircuitConnection connection = await OpenMeetPageAsync(page);

        // Act
        await LoseConnectionUntilFailedAsync(page, connection);

        // Assert
        await ExpectOnlyTextAsync(page, FailedText);
        await Expect(RetryButton(page)).ToBeVisibleAsync();

        await connection.AllowReconnectAsync();
        await ReconnectingPage.RunClockThroughRetryAsync(page);
        await ExpectRecoveredWithoutReloadAsync(page);
    }

    [Fact]
    public async Task LongLoss_WithSessionGone_ReloadsByItself()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.Clock.InstallAsync();
        CircuitConnection connection = await OpenMeetPageAsync(page);
        await connection.ForgetCircuitAsync();

        // Act
        await LoseConnectionUntilFailedAsync(page, connection);
        await connection.AllowReconnectAsync();
        await ReconnectingPage.RunClockThroughRetryAsync(page);

        // Assert
        await ReconnectingPage.WaitForNewDocumentAsync(page);
        await Expect(Dialog(page)).ToBeHiddenAsync(HiddenTimeout);
        await ReconnectingPage.MarkDocumentAsync(page);
        await ExpectPageToAnswerAsync(page);
    }

    [Fact]
    public async Task AutomaticAttempts_DoubleTheWaitToTenSeconds_AndStartOverAfterRecovery()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.Clock.InstallAsync();
        CircuitConnection connection = await OpenMeetPageAsync(page);

        // Act
        await LoseConnectionUntilFailedAsync(page, connection);
        double[] firstLoss = await RunClockUntilAttemptsAsync(page, 6);
        await connection.AllowReconnectAsync();
        await ReconnectingPage.RunClockThroughRetryAsync(page);
        await Expect(Dialog(page)).ToBeHiddenAsync(HiddenTimeout);
        await LoseConnectionUntilFailedAsync(page, connection);
        double[] secondLoss = await RunClockUntilAttemptsAsync(page, 1);

        // Assert
        ExpectWaits(firstLoss, 1_000, 2_000, 4_000, 8_000, 10_000, 10_000);
        ExpectWaits(secondLoss, 1_000);
    }

    [Fact]
    public async Task RetryButton_ReconnectsAtOnce()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.Clock.InstallAsync();
        CircuitConnection connection = await OpenMeetPageAsync(page);
        await LoseConnectionUntilFailedAsync(page, connection);
        await PauseClockBetweenAttemptsAsync(page);
        await connection.AllowReconnectAsync();

        // Act
        await RetryButton(page).ClickAsync();

        // Assert
        await Expect(Dialog(page)).Not.ToHaveAttributeAsync("open", AnyValue(), new LocatorAssertionsToHaveAttributeOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.Clock.ResumeAsync();
        await ExpectRecoveredWithoutReloadAsync(page);
    }

    [Theory]
    [InlineData("button")]
    [InlineData("tab")]
    public async Task AttemptMadeAtOnce_WhenItFails_IsFollowedByAutomaticAttempts(string trigger)
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.Clock.InstallAsync();
        CircuitConnection connection = await OpenMeetPageAsync(page);
        await LoseConnectionUntilFailedAsync(page, connection);
        await PauseClockBetweenAttemptsAsync(page);
        int before = await AttemptCountAsync(page);

        // Act
        await TriggerAttemptAsync(page, trigger);
        await WaitForNoRunningAttemptAsync(page);

        // Assert
        (await AttemptCountAsync(page)).ShouldBe(before + 1);

        await connection.AllowReconnectAsync();
        await ReconnectingPage.RunClockThroughRetryAsync(page);
        await page.Clock.ResumeAsync();
        await ExpectRecoveredWithoutReloadAsync(page);
        (await AttemptCountAsync(page)).ShouldBe(before + 2);
    }

    [Fact]
    public async Task RunningAttempt_IsNotJoinedByAnother()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.Clock.InstallAsync();
        CircuitConnection connection = await OpenMeetPageAsync(page);
        await LoseConnectionUntilFailedAsync(page, connection);
        await PauseClockBetweenAttemptsAsync(page);
        int before = await AttemptCountAsync(page);
        Action release = await connection.HoldReconnectAsync();
        await TriggerAttemptAsync(page, "button");

        // Act
        await TriggerAttemptAsync(page, "button");
        await TriggerAttemptAsync(page, "tab");
        await ReconnectingPage.RunClockThroughRetryAsync(page);

        // Assert
        (await AttemptCountAsync(page)).ShouldBe(before + 1);

        release();
        await page.Clock.ResumeAsync();
        await ExpectRecoveredWithoutReloadAsync(page);
    }

    [Fact]
    public async Task PausedSession_ShowsDialog_AndResumesOnPress()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenMeetPageAsync(page);

        // Act
        await page.EvaluateAsync("() => Blazor.pauseCircuit()");

        // Assert
        await ExpectOnlyTextAsync(page, PausedText);

        await Dialog(page).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Halda áfram", Exact = true }).ClickAsync();
        await ExpectRecoveredWithoutReloadAsync(page);
    }

    private static ILocator Dialog(IPage page) => page.Locator("#components-reconnect-modal");

    private static ILocator RetryButton(IPage page) =>
        Dialog(page).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Reyna aftur", Exact = true });

    private static ILocator VisibleTexts(IPage page) => Dialog(page).Locator("p:visible");

    private static async Task ExpectOnlyTextAsync(IPage page, string text)
    {
        await Expect(VisibleTexts(page)).ToHaveTextAsync([text], new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(Dialog(page)).ToHaveAttributeAsync("open", AnyValue());
    }

    private static async Task ExpectOnlyTextAsync(IPage page, Regex text)
    {
        await Expect(VisibleTexts(page)).ToHaveTextAsync([text], new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(Dialog(page)).ToHaveAttributeAsync("open", AnyValue());
    }

    private static async Task ExpectRecoveredWithoutReloadAsync(IPage page)
    {
        await Expect(Dialog(page)).ToBeHiddenAsync(HiddenTimeout);
        await ExpectPageToAnswerAsync(page);
    }

    // Only a live page navigates inside its document.
    private static async Task ExpectPageToAnswerAsync(IPage page)
    {
        await page.Locator("nav.nav").GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Keppendur" }).ClickAsync();
        await Expect(page.Locator(".athletes-heading")).ToBeVisibleAsync(VisibleTimeout);
        (await ReconnectingPage.IsSameDocumentAsync(page)).ShouldBeTrue();
    }

    private static async Task LoseConnectionUntilFailedAsync(IPage page, CircuitConnection connection)
    {
        await page.EvaluateAsync("() => { window.__reconnectFailed = false; window.__attempts = []; }");
        await connection.BlockReconnectAsync();
        await connection.DropAsync();
        await ReconnectingPage.RunClockUntilReconnectFailedAsync(page);
    }

    // Stops the clock so that no automatic attempt comes between the steps of a test.
    private static async Task PauseClockBetweenAttemptsAsync(IPage page)
    {
        double now = await page.EvaluateAsync<double>("() => Date.now()");
        await page.Clock.PauseAtAsync(DateTimeOffset.FromUnixTimeMilliseconds((long)now + 1_000).UtcDateTime);
        await WaitForNoRunningAttemptAsync(page);
    }

    private static async Task TriggerAttemptAsync(IPage page, string trigger)
    {
        if (trigger == "button")
        {
            await RetryButton(page).ClickAsync();
            return;
        }

        // A headless page is always visible, so only the event of coming back to the tab is sent.
        await page.EvaluateAsync("() => document.dispatchEvent(new Event('visibilitychange'))");
    }

    private static async Task WaitForNoRunningAttemptAsync(IPage page)
    {
        long deadline = Environment.TickCount64 + PageConstants.DefaultTimeoutMs;
        while (await page.EvaluateAsync<bool>("() => window.__attempts.some(attempt => attempt.ended === null)"))
        {
            Environment.TickCount64.ShouldBeLessThan(deadline, "an attempt to reconnect did not end");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    private static Task<int> AttemptCountAsync(IPage page) => page.EvaluateAsync<int>("() => window.__attempts.length");

    // The wait before each attempt, by the browser's clock.
    private static async Task<double[]> RunClockUntilAttemptsAsync(IPage page, int count)
    {
        for (int step = 0; step < 40 && await AttemptCountAsync(page) < count; step++)
        {
            await ReconnectingPage.RunClockThroughRetryAsync(page);
            await WaitForNoRunningAttemptAsync(page);
        }

        double[] waits = await page.EvaluateAsync<double[]>(
            "() => window.__attempts.map((attempt, i, all) => attempt.started - (i === 0 ? window.__failedAt : all[i - 1].ended))");
        waits.Length.ShouldBeGreaterThanOrEqualTo(count);
        return waits[..count];
    }

    private static void ExpectWaits(double[] waits, params int[] expected)
    {
        waits.Length.ShouldBe(expected.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            // Timers fire on whole milliseconds.
            waits[i].ShouldBeInRange((expected[i] * 0.8) - 2, (expected[i] * 1.2) + 2, $"wait {i + 1}");
        }
    }

    [GeneratedRegex(@"^\s*Samband rofið\. Reyni aftur eftir [1-9]\d* sek\.\s*$")]
    private static partial Regex SecondsToNextAttempt();

    [GeneratedRegex("")]
    private static partial Regex AnyValue();

    private async Task<CircuitConnection> OpenMeetPageAsync(IPage page)
    {
        await page.SetViewportSizeAsync(1280, 900);
        CircuitConnection connection = await CircuitConnection.RouteAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetSlug}");
        await Expect(page.Locator("h1#meet-title")).ToBeVisibleAsync(VisibleTimeout);
        await ReconnectingPage.MarkDocumentAsync(page);
        await ReconnectingPage.ListenForReconnectFailedAsync(page);

        // Blazor keeps its own reference to reconnect, so only the attempts of the page's script are recorded.
        await page.EvaluateAsync(
            """
            () => {
                window.__attempts = [];
                document.getElementById('components-reconnect-modal').addEventListener(
                    'components-reconnect-state-changed',
                    event => { if (event.detail.state === 'failed') { window.__failedAt = Date.now(); } });
                const reconnect = Blazor.reconnect;
                Blazor.reconnect = async () => {
                    const attempt = { started: Date.now(), ended: null };
                    window.__attempts.push(attempt);
                    try { return await reconnect(); } finally { attempt.ended = Date.now(); }
                };
            }
            """);
        return connection;
    }
}
