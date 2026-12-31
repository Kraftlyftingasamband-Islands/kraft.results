using Microsoft.Playwright;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Errors;

public class AccessDeniedPageTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task AdminPage_ForSignedInNonAdmin_ShowsRedLightsAndFrontPageLink()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await _fixture.LoginAsync(page, TestDataSeeder.NonAdminUsername, TestDataSeeder.NonAdminPassword);

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/users/create");
        ILocator heading = page.Locator("h1.system-message-title");
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(heading).ToHaveTextAsync("Aðgangur bannaður");
        await Expect(page.Locator(".system-message-kicker")).ToHaveTextAsync("Ógild lyfta");
        await Expect(page.Locator(".system-message .referee-lights")).ToHaveAttributeAsync("aria-hidden", "true");
        await Expect(page.Locator(".system-message .referee-light--red")).ToHaveCountAsync(3);

        ILocator frontPage = page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Á forsíðu" });
        await Expect(frontPage).ToHaveAttributeAsync("href", "/");
    }
}
