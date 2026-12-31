using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Errors;

public class NotFoundPageTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task UnknownUrl_ShowsRedLightsSearchAndLinks()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        IResponse? response = await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/thessi-slod-er-ekki-til");
        ILocator heading = page.Locator("h1.system-message-title");
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        response.ShouldNotBeNull().Status.ShouldBe(404);
        await Expect(heading).ToHaveTextAsync("Síðan fannst ekki");
        await Expect(page.Locator(".system-message-kicker")).ToHaveTextAsync("Ógild lyfta");
        await Expect(page.Locator(".system-message .referee-lights")).ToHaveAttributeAsync("aria-hidden", "true");
        await Expect(page.Locator(".system-message .referee-light--red")).ToHaveCountAsync(3);
        await Expect(page.Locator(".system-message .global-search-input")).ToBeVisibleAsync();

        ILocator links = page.Locator(".system-links a");
        await Expect(links).ToHaveTextAsync(["Mót", "Keppendur", "Met"]);
        await Expect(links.Nth(0)).ToHaveAttributeAsync("href", "/meets");
        await Expect(links.Nth(1)).ToHaveAttributeAsync("href", "/athletes");
        await Expect(links.Nth(2)).ToHaveAttributeAsync("href", "/records");
    }
}
