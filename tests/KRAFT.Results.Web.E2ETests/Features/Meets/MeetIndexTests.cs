using System.Globalization;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Meets;

public class MeetIndexTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task LoadsMeetIndex_WithUpcomingAndLatestResults()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets");
        ILocator heading = page.Locator(".page-header h1");
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(heading).ToHaveTextAsync(
            "Mót",
            new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });

        ILocator sectionHeadings = page.Locator("h2.meet-overview-heading");
        await Expect(sectionHeadings).ToHaveTextAsync(
            ["Framundan", "Nýjustu úrslit", "Öll ár"],
            new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task LoadsMeetIndex_WithSpecificYear()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetYear}");
        ILocator headingButton = page.Locator(".page-header h1 > button");
        await Expect(headingButton).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        string year = TestDataSeeder.SeededMeetYear.ToString(CultureInfo.InvariantCulture);
        await Expect(headingButton).ToHaveTextAsync(
            $"Mót {year}",
            new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(headingButton).ToHaveAttributeAsync("aria-expanded", "false");

        ILocator meetItems = page.Locator("a.meet-row");
        await Expect(meetItems.First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(meetItems).Not.ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });

        await headingButton.ClickAsync();
        ILocator currentSquare = page.Locator(".meet-board [aria-current='page']");
        await Expect(currentSquare).ToHaveAttributeAsync(
            "href",
            $"/meets/{year}",
            new LocatorAssertionsToHaveAttributeOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task YearBoard_DoesNotScrollPageSideways_OnPhone()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(390, 844);

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets");
        await Expect(page.Locator(".meet-board a").First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        int overflow = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        overflow.ShouldBeLessThanOrEqualTo(0);
    }
}
