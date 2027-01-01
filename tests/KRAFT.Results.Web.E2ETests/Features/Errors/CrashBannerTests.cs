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

        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/");
        ILocator banner = page.Locator("#blazor-error-ui");
        await Expect(banner).ToBeAttachedAsync(new LocatorAssertionsToBeAttachedOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await page.AddStyleTagAsync(new PageAddStyleTagOptions { Content = "#blazor-error-ui { display: block !important; }" });

        // Assert
        await Expect(banner).ToHaveAttributeAsync("role", "alert");
        await Expect(banner.Locator(".crash-text")).ToHaveTextAsync("Síðan hætti að svara.");
        await Expect(banner.Locator(".crash-light")).ToHaveAttributeAsync("aria-hidden", "true");

        ILocator reload = banner.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Endurhlaða" });
        await Expect(reload).ToBeVisibleAsync();
    }
}
