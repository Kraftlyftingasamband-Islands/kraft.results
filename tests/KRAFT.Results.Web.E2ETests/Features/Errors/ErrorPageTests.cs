using System.Text.RegularExpressions;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Errors;

public class ErrorPageTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task ShowsRedWhiteRedLightsRetryAndReference()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await page.GotoAsync($"{_fixture.BaseUrl}/Error");
        ILocator heading = page.Locator("h1.system-message-title");
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(heading).ToHaveTextAsync("Eitthvað fór úrskeiðis");
        await Expect(page.Locator(".system-message-kicker")).ToHaveTextAsync("Ógild lyfta");
        await Expect(page.Locator(".system-message .referee-lights")).ToHaveAttributeAsync("aria-hidden", "true");

        ILocator lights = page.Locator(".system-message .referee-light");
        await Expect(lights).ToHaveCountAsync(3);
        await Expect(lights.Nth(0)).ToHaveClassAsync("referee-light referee-light--red");
        await Expect(lights.Nth(1)).ToHaveClassAsync("referee-light referee-light--white");
        await Expect(lights.Nth(2)).ToHaveClassAsync("referee-light referee-light--red");

        ILocator retry = page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Reyna aftur" });
        await Expect(retry).ToHaveAttributeAsync("href", "/Error");
        await Expect(page.Locator(".system-reference")).ToHaveTextAsync(new Regex("^Villunúmer: \\S+$"));
    }

    [Fact]
    public async Task ShowsNoDevelopmentModeText()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await page.GotoAsync($"{_fixture.BaseUrl}/Error");
        await Expect(page.Locator("h1.system-message-title")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        string body = await page.Locator("body").InnerTextAsync();
        body.ShouldNotContain("Development");
        body.ShouldNotContain("ASPNETCORE_ENVIRONMENT");
    }

    [Fact]
    public async Task RendersWithoutInteractiveServerComponents()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        IResponse? response = await page.GotoAsync($"{_fixture.BaseUrl}/Error");
        string html = await response.ShouldNotBeNull().TextAsync();

        // Assert
        html.ShouldContain("system-message-title");
        html.ShouldNotContain("\"type\":\"server\"");
    }
}
