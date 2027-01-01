using System.Text.RegularExpressions;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Records;

public class RecordsPageTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task OpensOnTheMenOpenClassicBoard()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/records");

        // Assert
        await Expect(page.Locator("h1")).ToHaveTextAsync("Íslandsmet", new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator("[aria-label='Kyn'] button[aria-pressed='true']")).ToHaveTextAsync("Karlar", new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator("[aria-label='Tegund búnaðar'] button[aria-pressed='true']")).ToHaveTextAsync("Án búnaðar", new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });

        ILocator rows = page.Locator(".board-table tbody tr");
        await Expect(rows.First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(".board-table thead th")).ToHaveTextAsync(
            ["Flokkur", "Hnébeygja", "Bekkpressa", "Réttstöðulyfta", "Samtala"],
            new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task EraMenu_ListsEveryEra_WithTheCurrentEraSelected()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/records");
        ILocator eraMenu = page.Locator("select.board-era");
        await Expect(eraMenu).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(eraMenu.Locator("option")).ToHaveCountAsync(2, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(eraMenu).ToHaveValueAsync("current-era", new LocatorAssertionsToHaveValueOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task ChoosingAnOlderEra_UpdatesTheAddress_AndShowsTheNotice()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/records");
        ILocator eraMenu = page.Locator("select.board-era:enabled");
        await Expect(eraMenu).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await eraMenu.SelectOptionAsync("historical-era");

        // Assert
        await Expect(page).ToHaveURLAsync(new Regex("/records/m/open\\?equipmentType=equipped&era=historical-era$"), new PageAssertionsToHaveURLOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(".board-old")).ToContainTextAsync("Historical Era", new LocatorAssertionsToContainTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(".board-table tbody tr").First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task LoadsAnOlderEraBoard_FromItsAddress()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/records/m/open?equipmentType=equipped&era=historical-era");

        // Assert
        await Expect(page.Locator(".board-table tbody tr").First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator("select.board-era")).ToHaveValueAsync("historical-era", new LocatorAssertionsToHaveValueOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page).ToHaveTitleAsync(new Regex("Historical Era"), new PageAssertionsToHaveTitleOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task GenderSwitch_ReplacesTheAddress()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/records");
        ILocator women = page.Locator("[aria-label='Kyn'] button:enabled", new PageLocatorOptions { HasText = "Konur" });
        await Expect(women).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await women.ClickAsync();

        // Assert
        await Expect(page).ToHaveURLAsync(new Regex("/records/f/open\\?equipmentType=classic$"), new PageAssertionsToHaveURLOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator("[aria-label='Kyn'] button[aria-pressed='true']")).ToHaveTextAsync("Konur", new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task Phone_OpensOnTheTotalTab_WithoutSidewaysScroll()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(390, 844);

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/records");
        await Expect(page.Locator(".board-rows .board-row").First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(page.Locator(".board-table")).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(".board-lifts button[aria-pressed='true']")).ToHaveTextAsync("Samtala", new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        int overflow = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        overflow.ShouldBeLessThanOrEqualTo(0);
    }

    [Fact]
    public async Task NarrowPhone_ShowsBothSwitchesInFull()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(320, 700);

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/records");

        // Assert
        ILocator buttons = page.Locator(".board-controls button");
        await Expect(buttons).ToHaveCountAsync(4, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });

        foreach (ILocator button in await buttons.AllAsync())
        {
            await Expect(button).ToBeInViewportAsync(new LocatorAssertionsToBeInViewportOptions { Ratio = 1, Timeout = PageConstants.DefaultTimeoutMs });
        }
    }

    [Fact]
    public async Task Phone_LiftTab_IsKeptInTheAddress()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(390, 844);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/records");
        ILocator squatTab = page.Locator(".board-lifts button:enabled", new PageLocatorOptions { HasText = "Beygja" });
        await Expect(squatTab).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await squatTab.ClickAsync();

        // Assert
        await Expect(page).ToHaveURLAsync(new Regex("lift=squat"), new PageAssertionsToHaveURLOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(".board-lifts button[aria-pressed='true']")).ToHaveTextAsync("Beygja", new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }
}
