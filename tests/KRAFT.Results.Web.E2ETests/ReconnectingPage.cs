using Microsoft.Playwright;

namespace KRAFT.Results.Web.E2ETests;

// What a test needs to follow a page that has lost its circuit until the page is back.
internal static class ReconnectingPage
{
    // The mark survives a reconnect and is gone once the document has been replaced.
    internal static async Task MarkDocumentAsync(IPage page) => await page.EvaluateAsync("() => window.__sameDocument = true");

    internal static Task<bool> IsSameDocumentAsync(IPage page) => page.EvaluateAsync<bool>("() => window.__sameDocument === true");

    internal static async Task WaitForNewDocumentAsync(IPage page)
    {
        await page.WaitForFunctionAsync(
            "() => window.__sameDocument === undefined",
            null,
            new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await InteractivePage.WaitForMarkerAsync(page);
    }

    internal static async Task ListenForReconnectFailedAsync(IPage page) =>
        await page.EvaluateAsync(
            """
            () => document.getElementById('components-reconnect-modal').addEventListener(
                'components-reconnect-state-changed',
                event => { if (event.detail.state === 'failed') { window.__reconnectFailed = true; } })
            """);

    // Blazor waits between its attempts before it reports "failed", so the browser's clock is moved past those waits.
    internal static async Task RunClockUntilReconnectFailedAsync(IPage page)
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
    internal static Task RunClockThroughRetryAsync(IPage page) => page.Clock.RunForAsync(12_000);
}
