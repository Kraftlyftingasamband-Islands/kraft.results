using System.Text.RegularExpressions;

using KRAFT.Results.Tests.Shared;

using Microsoft.Playwright;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Rankings;

public class RankingsTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task LoadsRankingsPage()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/rankings");
        ILocator heading = page.Locator("h1");
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(heading).ToHaveTextAsync(new Regex(@"^Stigatöflur( \d{4})?$"), new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });

        ILocator filters = page.Locator(".rankings-filters");
        await Expect(filters).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task ShowsAStrengthMapWithADotPerRankedLifter()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(1280, 900);

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/rankings?year={TestDataSeeder.SeededMeetYear}&equipmentType=equipped");

        // Assert
        ILocator map = page.Locator(".map-card");
        await Expect(map).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(map.Locator("h2")).ToHaveTextAsync("Karlar");
        await Expect(map.Locator(".map-svg--wide .map-pt")).ToHaveCountAsync(1);
        await Expect(map.Locator(".map-svg--wide .map-line")).ToHaveCountAsync(4);
    }

    [Fact]
    public async Task PointingAtADot_HighlightsItsLifterAndNamesThemInTheCaption()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(1280, 900);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/rankings?year={TestDataSeeder.SeededMeetYear}&equipmentType=equipped");
        ILocator dot = page.Locator(".map-svg--wide .map-pt[data-rank='1']");
        await Expect(dot).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(".rankings-filters button").First).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await dot.HoverAsync(new LocatorHoverOptions { Force = true });

        // Assert
        await Expect(page.Locator(".rankings-podium-card--hot")).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(".map-caption strong")).ToHaveTextAsync($"{TestSeedConstants.Athlete.FirstName} {TestSeedConstants.Athlete.LastName}");
    }

    [Fact]
    public async Task AsksForEquipment_InsteadOfAMap_WhenEquipmentIsAll()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/rankings?year={TestDataSeeder.SeededMeetYear}&equipmentType=all");

        // Assert
        await Expect(page.Locator(".rankings-map-note")).ToHaveTextAsync(
            "Veldu með eða án búnaðar til að sjá kortið.",
            new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(".map-card")).ToHaveCountAsync(0);
    }
}
