using Microsoft.Playwright;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Layout;

public sealed class NavMenuTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task MainMenu_HasIcelandicName()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(1280, 900);

        // Act
        await InteractivePage.OpenInteractiveAsync(page, _fixture.BaseUrl);

        // Assert
        await Expect(page.GetByRole(AriaRole.Navigation, new PageGetByRoleOptions { Name = "Aðalvalmynd", Exact = true })).ToBeVisibleAsync();
    }
}
