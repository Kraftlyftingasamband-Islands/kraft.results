using System.Text.RegularExpressions;

using Microsoft.Playwright;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Meets;

public class MeetDetailsTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task LoadsMeetDetails()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act — navigate via meet index to use Blazor enhanced navigation
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetYear}");
        ILocator firstMeetLink = page.Locator("a.meet-row").First;
        await Expect(firstMeetLink).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await firstMeetLink.ClickAsync();
        await Expect(page).ToHaveURLAsync(
            new Regex($"/meets/{Regex.Escape(TestDataSeeder.SeededMeetSlug)}$"),
            new PageAssertionsToHaveURLOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Wait for the meet details page to render
        ILocator resultsHeading = page.Locator("h2", new PageLocatorOptions { HasText = "Úrslit" });
        await Expect(resultsHeading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(resultsHeading).ToHaveTextAsync("Úrslit", new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }
}
