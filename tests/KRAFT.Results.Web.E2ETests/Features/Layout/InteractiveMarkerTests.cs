using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Layout;

public class InteractiveMarkerTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task OpenedPage_HasExactlyOneMarker()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/login");

        // Assert
        await Expect(page.Locator(InteractivePage.Marker)).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task InAppNavigation_KeepsExactlyOneMarker_InTheSameDocument()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(1280, 900);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/login");
        await page.EvaluateAsync("() => window.__sameDocument = true");

        // Act
        await page.Locator("nav.nav").GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Keppendur" }).ClickAsync();
        await Expect(page.Locator(".athletes-heading")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(page.Locator(InteractivePage.Marker)).ToHaveCountAsync(1);
        bool sameDocument = await page.EvaluateAsync<bool>("() => window.__sameDocument === true");
        sameDocument.ShouldBeTrue();
    }

    [Fact]
    public async Task StaticErrorPage_HasNoMarker()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await page.GotoAsync($"{_fixture.BaseUrl}/Error");

        // Assert
        await Expect(page.Locator("h1.system-message-title")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(InteractivePage.Marker)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task LinkFromErrorPage_LeadsToPageWithMarker()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(1280, 900);
        await page.GotoAsync($"{_fixture.BaseUrl}/Error");

        // Act
        await page.Locator("nav.nav").GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Keppendur" }).ClickAsync();
        await Expect(page.Locator(".athletes-heading")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(page.Locator(InteractivePage.Marker)).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }
}
