using KRAFT.Results.Tests.Shared;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Search;

public class SiteSearchKeyboardTests(PlaywrightFixture fixture)
{
    private const string TopBarSearch = ".top-bar-search .global-search-input";
    private const string MenuSearch = "#main-nav .global-search-input";
    private const string NotFoundSearch = "main .global-search-input";
    private const int PhoneWidth = 390;

    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task Slash_OnFrontPage_PutsCursorInTopBarSearchWithoutTypingSlash()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(1280, 900);
        await InteractivePage.OpenInteractiveAsync(page, _fixture.BaseUrl);

        // Act
        await page.Keyboard.PressAsync("/");

        // Assert
        await Expect(page.Locator(TopBarSearch)).ToBeFocusedAsync();
        await Expect(page.Locator(TopBarSearch)).ToHaveValueAsync(string.Empty);
    }

    [Fact]
    public async Task Slash_InTextField_IsTypedThere()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(1280, 900);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/login");
        ILocator username = page.Locator("#username");
        await username.FocusAsync();

        // Act
        await page.Keyboard.PressAsync("/");

        // Assert
        await Expect(username).ToBeFocusedAsync();
        await Expect(username).ToHaveValueAsync("/");
    }

    [Fact]
    public async Task Slash_WithDialogOpen_LeavesCursorInDialog()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(1280, 900);
        await _fixture.LoginAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetSlug}");
        ILocator deleteButton = page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Eyða" });
        await deleteButton.ClickAsync();
        ILocator dialog = page.Locator("dialog[open]");
        await Expect(dialog).ToBeVisibleAsync();

        // Act
        await page.Keyboard.PressAsync("/");

        // Assert
        bool focusInDialog = await dialog.EvaluateAsync<bool>("d => d.contains(document.activeElement)");
        focusInDialog.ShouldBeTrue();
        await Expect(page.Locator(TopBarSearch)).Not.ToBeFocusedAsync();
    }

    [Fact]
    public async Task Slash_OnOperatorScreen_DoesNotMoveCursorToSearch()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(1280, 900);
        await _fixture.LoginAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetSlug}/platforms/1");
        await Expect(page.Locator(".op-root")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await page.Keyboard.PressAsync("/");

        // Assert
        await Expect(page.Locator(TopBarSearch)).Not.ToBeFocusedAsync();
    }

    [Fact]
    public async Task Slash_OnNotFoundPage_PutsCursorInTopBarSearch()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(1280, 900);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/thessi-slod-er-ekki-til");
        await Expect(page.Locator(NotFoundSearch)).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await page.Keyboard.PressAsync("/");

        // Assert
        await Expect(page.Locator(TopBarSearch)).ToBeFocusedAsync();
    }

    [Fact]
    public async Task Slash_OnNotFoundPageOnPhoneWithMenuClosed_PutsCursorInPageSearch()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(PhoneWidth, 844);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/thessi-slod-er-ekki-til");
        await Expect(page.Locator(NotFoundSearch)).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await page.Keyboard.PressAsync("/");

        // Assert
        await Expect(page.Locator(NotFoundSearch)).ToBeFocusedAsync();
    }

    [Fact]
    public async Task Slash_OnPhoneWithMenuOpen_PutsCursorInMenuSearch()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(PhoneWidth, 844);
        await InteractivePage.OpenInteractiveAsync(page, _fixture.BaseUrl);
        await OpenMenuAsync(page);

        // Act
        await page.Keyboard.PressAsync("/");

        // Assert
        await Expect(page.Locator(MenuSearch)).ToBeFocusedAsync();
        await Expect(page.Locator(MenuSearch)).ToHaveValueAsync(string.Empty);
    }

    [Fact]
    public async Task Slash_OnPhoneWithMenuClosed_DoesNotMoveCursorToSearch()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(PhoneWidth, 844);
        await InteractivePage.OpenInteractiveAsync(page, _fixture.BaseUrl);
        await OpenMenuAsync(page);
        await page.Locator(".navbar-toggler").ClickAsync();
        await Expect(page.Locator("#main-nav")).Not.ToHaveClassAsync(new System.Text.RegularExpressions.Regex("is-open"));

        // Act
        await page.Keyboard.PressAsync("/");

        // Assert
        bool searchFocused = await page.EvaluateAsync<bool>("() => document.activeElement?.classList.contains('global-search-input') === true");
        searchFocused.ShouldBeFalse();
    }

    [Fact]
    public async Task KeyboardOnly_FromSlashToLiftersPage()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(1280, 900);
        await InteractivePage.OpenInteractiveAsync(page, _fixture.BaseUrl);
        await page.Keyboard.PressAsync("/");
        await Expect(page.Locator(TopBarSearch)).ToBeFocusedAsync();

        // Act
        await page.Keyboard.TypeAsync(TestSeedConstants.Athlete.LastName);
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await Expect(page).ToHaveURLAsync(
            $"{_fixture.BaseUrl}/athletes/{TestSeedConstants.Athlete.Slug}",
            new PageAssertionsToHaveURLOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(TopBarSearch)).ToHaveValueAsync(string.Empty);
    }

    private static async Task OpenMenuAsync(IPage page)
    {
        await page.Locator(".navbar-toggler").ClickAsync();
        await Expect(page.Locator("#main-nav")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("is-open"));
    }
}
