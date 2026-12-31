using System.Text.RegularExpressions;

using KRAFT.Results.Tests.Shared;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Athletes;

public class AthletesIndexTests(PlaywrightFixture fixture)
{
    private const string SeededAthleteName = $"{TestSeedConstants.Athlete.FirstName} {TestSeedConstants.Athlete.LastName}";

    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task LoadsAthletesPage_WithActiveAthletesHeading()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/athletes");

        // Assert
        await Expect(page.Locator("h1")).ToHaveTextAsync("Keppendur", new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(".athletes-heading h2")).ToHaveTextAsync(new Regex(@"^Virkir keppendur \(\d+\)$"), new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.GetByLabel("Finna keppanda")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task KeepsServerRenderedOverview_WithoutSpinner_WhenPageBecomesInteractive()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.AddInitScriptAsync("""
            window.__dataLoaderSpinnerSeen = false;
            new MutationObserver(() => {
                if (document.querySelector('.data-loader-status')) {
                    window.__dataLoaderSpinnerSeen = true;
                }
            }).observe(document, { childList: true, subtree: true });
            """);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/athletes");

        // Act
        await SearchAsync(page, TestSeedConstants.Athlete.LastName, SeededAthleteLink(page));

        // Assert
        bool spinnerSeen = await page.EvaluateAsync<bool>("() => window.__dataLoaderSpinnerSeen");
        spinnerSeen.ShouldBeFalse();
    }

    [Fact]
    public async Task Search_ShowsMatchingAthleteLinkingToAthletePage_AndKeepsQueryInAddress()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/athletes");
        ILocator athlete = SeededAthleteLink(page);

        // Act
        await SearchAsync(page, TestSeedConstants.Athlete.FirstName.ToLowerInvariant(), athlete);

        // Assert
        await Expect(athlete).ToHaveAttributeAsync("href", $"/athletes/{TestSeedConstants.Athlete.Slug}");
        await Expect(page).ToHaveURLAsync(new Regex($"search={TestSeedConstants.Athlete.FirstName.ToLowerInvariant()}$"));
    }

    [Fact]
    public async Task Search_RestoresQueryFromAddress()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/athletes?search={TestSeedConstants.Athlete.LastName}");

        // Assert
        await Expect(page.GetByLabel("Finna keppanda")).ToHaveValueAsync(TestSeedConstants.Athlete.LastName, new LocatorAssertionsToHaveValueOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(SeededAthleteLink(page)).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task Search_ShowsNoMatchMessage_WhenNoAthleteMatches()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/athletes");
        ILocator noMatch = page.Locator(".athlete-search-empty", new PageLocatorOptions { HasText = "Enginn keppandi passar við „zzzznonexistent“." });

        // Act
        await SearchAsync(page, "zzzznonexistent", noMatch);

        // Assert
        await Expect(page.Locator(".athlete-row")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task DoesNotScrollPageSideways_OnPhone()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(390, 844);

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/athletes");
        await Expect(page.Locator(".athletes-heading h2")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        int overflow = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        overflow.ShouldBeLessThanOrEqualTo(0);
    }

    private static ILocator SeededAthleteLink(IPage page) =>
        page.Locator(".athlete-row a.athlete-name", new PageLocatorOptions { HasText = SeededAthleteName });

    private static async Task SearchAsync(IPage page, string query, ILocator expected)
    {
        await page.GetByLabel("Finna keppanda").FillAsync(query);

        // The overview can already show the expected element, so the address tells that the search has taken effect.
        await Expect(page).ToHaveURLAsync(new Regex("[?&]search="), new PageAssertionsToHaveURLOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(expected.First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }
}
