using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Meets;

public class MeetBarTests(PlaywrightFixture fixture)
{
    private const int PhoneWidth = 390;

    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task MeetPage_DoesNotScrollSideways_ForAnAdminAtPhoneWidth()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(PhoneWidth, 844);
        await _fixture.LoginAsync(page);

        // Act
        await page.GotoAsync($"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetSlug}");
        ILocator bar = page.Locator("nav.meet-bar");
        await Expect(bar.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Breyta", Exact = true }))
            .ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(bar.Locator("a[aria-current='page']")).ToHaveTextAsync("Mótssíða");
        int overflow = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        overflow.ShouldBeLessThanOrEqualTo(0);
        LocatorBoundingBoxResult box = await bar.BoundingBoxAsync() ?? throw new InvalidOperationException("The bar is not shown.");
        (box.X + box.Width).ShouldBeLessThanOrEqualTo(PhoneWidth);
    }
}
