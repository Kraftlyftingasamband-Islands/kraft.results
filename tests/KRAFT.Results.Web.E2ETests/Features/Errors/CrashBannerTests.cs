using Microsoft.Playwright;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Errors;

public class CrashBannerTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task Banner_ReadsPageStoppedRespondingWithReload()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await page.GotoAsync($"{_fixture.BaseUrl}/");
        ILocator banner = page.Locator("#blazor-error-ui");
        await Expect(banner).ToBeAttachedAsync(new LocatorAssertionsToBeAttachedOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        // A style rule in <head> outlasts the circuit replacing the prerendered layout, which an inline style on the banner does not.
        await page.AddStyleTagAsync(new PageAddStyleTagOptions { Content = "#blazor-error-ui { display: block !important; }" });

        // Assert
        await Expect(banner).ToHaveAttributeAsync("role", "alert");
        await Expect(banner.Locator(".crash-text")).ToHaveTextAsync("Síðan hætti að svara.");
        await Expect(banner.Locator(".crash-light")).ToHaveAttributeAsync("aria-hidden", "true");

        ILocator reload = banner.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Endurhlaða" });
        await Expect(reload).ToBeVisibleAsync();
    }
}
