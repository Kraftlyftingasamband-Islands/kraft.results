using Microsoft.Playwright;

namespace KRAFT.Results.Web.E2ETests;

// The app marks itself in the DOM once it answers clicks and keys; prerendered and static pages have no mark.
internal static class InteractivePage
{
    internal const string Marker = "[data-interactive]";

    internal static async Task<IResponse?> OpenInteractiveAsync(IPage page, string url)
    {
        IResponse? response = await page.GotoAsync(url);
        await WaitForMarkerAsync(page);
        return response;
    }

    internal static async Task<IResponse?> ReloadInteractiveAsync(IPage page)
    {
        IResponse? response = await page.ReloadAsync();
        await WaitForMarkerAsync(page);
        return response;
    }

    // Attached, not visible: the top bar that carries the mark is hidden on narrow screens.
    internal static Task WaitForMarkerAsync(IPage page) =>
        page.Locator(Marker).First.WaitForAsync(new LocatorWaitForOptions
        {
            State = WaitForSelectorState.Attached,
            Timeout = PageConstants.DefaultTimeoutMs,
        });
}
