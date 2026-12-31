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
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetSlug}");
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

    [Fact]
    public async Task EditPage_OpensWithTheCurrentLinkInView_AndDoesNotScrollSideways_AtPhoneWidth()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(PhoneWidth, 844);
        await _fixture.LoginAsync(page);

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetSlug}/edit");
        ILocator bar = page.Locator("nav.meet-bar");
        ILocator current = bar.Locator("a[aria-current='page']");
        await Expect(current).ToHaveTextAsync("Breyta", new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.WaitForFunctionAsync(
            "() => { const b = document.querySelector('nav.meet-bar'); return b && (b.scrollWidth <= b.clientWidth || b.scrollLeft > 0); }",
            null,
            new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        LocatorBoundingBoxResult barBox = await bar.BoundingBoxAsync() ?? throw new InvalidOperationException("The bar is not shown.");
        LocatorBoundingBoxResult linkBox = await current.BoundingBoxAsync() ?? throw new InvalidOperationException("The current link is not shown.");
        linkBox.X.ShouldBeGreaterThanOrEqualTo(barBox.X);
        (linkBox.X + linkBox.Width).ShouldBeLessThanOrEqualTo(barBox.X + barBox.Width + 0.5f);
        int overflow = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        overflow.ShouldBeLessThanOrEqualTo(0);
        (await page.EvaluateAsync<double>("() => window.scrollY")).ShouldBe(0);
    }
}
