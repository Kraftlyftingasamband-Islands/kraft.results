using System.Text.RegularExpressions;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Meets;

public class CreateMeetPageTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task DisplaysCreateMeetForm_WhenLoggedInAsAdmin()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await _fixture.LoginAsync(page);

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/create");

        ILocator heading = page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Nýtt mót" });
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(heading).ToBeVisibleAsync();
    }

    [Fact]
    public async Task DisplaysAllFormFields()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await _fixture.LoginAsync(page);

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/create");

        ILocator heading = page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Nýtt mót" });
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        ILocator nafnLabel = page.GetByText("Nafn", new PageGetByTextOptions { Exact = true });
        await Expect(nafnLabel).ToBeVisibleAsync();

        ILocator dagsetningLabel = page.GetByText("Dagsetning", new PageGetByTextOptions { Exact = true });
        await Expect(dagsetningLabel).ToBeVisibleAsync();

        ILocator tegundLabel = page.GetByText("Tegund móts", new PageGetByTextOptions { Exact = true });
        await Expect(tegundLabel).ToBeVisibleAsync();
    }

    [Fact]
    public async Task CreatesMeet_WhenFormSubmittedWithValidData()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await _fixture.LoginAsync(page);

        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/create");

        ILocator heading = page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Nýtt mót" });
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await page.Locator("#title").FillAsync($"E2E Test Meet {Guid.NewGuid():N}");
        await page.Locator("#start-date").FillAsync("2026-06-15");
        await page.Locator("#meet-type").SelectOptionAsync(new SelectOptionValue { Label = "Kraftlyftingar" });
        await page.Locator("button[type='submit']").ClickAsync();

        // Assert — should open the new meet's page on success
        await Expect(page).ToHaveURLAsync(
            new Regex("/meets/e2e-test-meet-[0-9a-f]{32}-2026$"),
            new PageAssertionsToHaveURLOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task SavesTwoMeetsInARow_WithSaveAndAnother()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await _fixture.LoginAsync(page);

        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/create");
        ILocator heading = page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Nýtt mót" });
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        string firstTitle = $"E2E Series Meet {Guid.NewGuid():N}";
        string secondTitle = $"E2E Series Meet {Guid.NewGuid():N}";

        // Act
        await page.Locator("#title").FillAsync(firstTitle);
        await page.Locator("#start-date").FillAsync("2026-08-01");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Vista og skrá annað" }).ClickAsync();

        // Assert
        await Expect(page.GetByRole(AriaRole.Status).Filter(new LocatorFilterOptions { HasText = "Mót vistað:" }))
            .ToHaveTextAsync(
                $"Mót vistað: {firstTitle}, 01.08.2026",
                new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator("#title")).ToBeFocusedAsync();
        await Expect(page.Locator("#title")).ToHaveValueAsync(string.Empty);

        // Act
        await page.Locator("#title").FillAsync(secondTitle);
        await page.Locator("#start-date").FillAsync("2026-08-02");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Vista og skrá annað" }).ClickAsync();

        // Assert
        await Expect(page.GetByRole(AriaRole.Status).Filter(new LocatorFilterOptions { HasText = "Mót vistað:" }))
            .ToHaveTextAsync(
                $"Mót vistað: {secondTitle}, 02.08.2026",
                new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator("#title")).ToBeFocusedAsync();
        await Expect(heading).ToBeVisibleAsync();
    }

    [Fact]
    public async Task PicksAnEarlierMeetWithoutSaving_WhenArrowDownAndEnterArePressed()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await _fixture.LoginAsync(page);

        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/create");
        ILocator heading = page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Nýtt mót" });
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        string token = Guid.NewGuid().ToString("N");
        string earlierTitle = $"E2E Earlier Meet {token}";
        ILocator title = page.Locator("#title");
        ILocator savedMessage = page.GetByRole(AriaRole.Status).Filter(new LocatorFilterOptions { HasText = "Mót vistað:" });
        ILocator listbox = page.GetByRole(AriaRole.Listbox, new PageGetByRoleOptions { Name = "Fyrri mót", IncludeHidden = true });
        ILocator option = listbox.GetByRole(AriaRole.Option);

        await title.FillAsync(earlierTitle);
        await page.Locator("#start-date").FillAsync("2026-09-05");
        await page.GetByRole(AriaRole.Switch, new PageGetByRoleOptions { Name = "Án búnaðar" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Vista og skrá annað" }).ClickAsync();
        await Expect(savedMessage).ToHaveTextAsync(
            $"Mót vistað: {earlierTitle}, 05.09.2026",
            new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // A date that a save would accept, so that an Enter that saved would leave the page.
        await page.Locator("#start-date").FillAsync("2027-09-04");
        await title.PressSequentiallyAsync(token);
        await Expect(option).ToHaveTextAsync([new Regex(earlierTitle)], new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(listbox.Locator("[role='option'][aria-selected='true']")).ToHaveCountAsync(0);

        // Act
        await title.PressAsync("Enter");

        // Assert
        await Expect(title).ToHaveAttributeAsync("aria-expanded", "false", new LocatorAssertionsToHaveAttributeOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(title).ToHaveValueAsync(token);
        await Expect(page.GetByRole(AriaRole.Switch, new PageGetByRoleOptions { Name = "Án búnaðar" })).ToHaveAttributeAsync("aria-checked", "false");

        // Act
        await title.PressSequentiallyAsync(" ");
        await Expect(option).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await title.PressAsync("ArrowDown");
        await Expect(listbox.Locator("[role='option'][aria-selected='true']")).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await title.PressAsync("Enter");

        // Assert
        await Expect(title).ToHaveValueAsync(earlierTitle, new LocatorAssertionsToHaveValueOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator("#start-date")).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.GetByRole(AriaRole.Switch, new PageGetByRoleOptions { Name = "Án búnaðar" })).ToHaveAttributeAsync("aria-checked", "true");
        await Expect(savedMessage).ToHaveTextAsync($"Mót vistað: {earlierTitle}, 05.09.2026");
        await Expect(heading).ToBeVisibleAsync();
    }

    [Fact]
    public async Task ShowsDuplicateError_WhenMeetAlreadyExists()
    {
        // Arrange — create a meet first, then try to create the same one
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await _fixture.LoginAsync(page);

        string meetTitle = $"E2E Duplicate Meet {Guid.NewGuid():N}";

        // Create the first meet
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/create");
        ILocator heading = page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Nýtt mót" });
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        await page.Locator("#title").FillAsync(meetTitle);
        await page.Locator("#start-date").FillAsync("2026-07-01");
        await page.Locator("#meet-type").SelectOptionAsync(new SelectOptionValue { Label = "Kraftlyftingar" });
        await page.Locator("button[type='submit']").ClickAsync();

        await Expect(page).ToHaveURLAsync(
            new Regex("/meets/e2e-duplicate-meet-[0-9a-f]{32}-2026$"),
            new PageAssertionsToHaveURLOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act — try to create the same meet again
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/create");
        heading = page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Nýtt mót" });
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        await page.Locator("#title").FillAsync(meetTitle);
        await page.Locator("#start-date").FillAsync("2026-07-01");
        await page.Locator("#meet-type").SelectOptionAsync(new SelectOptionValue { Label = "Kraftlyftingar" });
        await page.Locator("button[type='submit']").ClickAsync();

        // Assert
        ILocator errorMessage = page.Locator("#meet-form-error");
        await Expect(errorMessage).ToHaveTextAsync(
            "Mót með þessu nafni og dagsetningu er þegar til.",
            new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task ShowsValidationErrors_WhenRequiredFieldsMissing()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await _fixture.LoginAsync(page);

        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/create");

        ILocator heading = page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Nýtt mót" });
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act — click submit without filling name or date (meet type is auto-selected)
        await page.Locator("button[type='submit']").ClickAsync();

        // Assert — should show validation messages
        ILocator validationMessages = page.Locator(".validation-message");
        await Expect(validationMessages.First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        await Expect(validationMessages).Not.ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task AsksBeforeLeaving_WhenFormHasUnsavedChanges()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await _fixture.LoginAsync(page);

        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/create");

        ILocator heading = page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Nýtt mót" });
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        await page.Locator("#title").FillAsync("E2E Unsaved Meet");
        await Expect(page.Locator(".save-bar-status")).ToHaveTextAsync("Óvistaðar breytingar");

        TaskCompletionSource<string> dialogShown = new();
        page.Dialog += async (_, dialog) =>
        {
            dialogShown.TrySetResult(dialog.Type);
            await dialog.DismissAsync();
        };

        // Act
        await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Hætta við" }).ClickAsync();

        // Assert
        string dialogType = await dialogShown.Task.WaitAsync(TimeSpan.FromMilliseconds(PageConstants.DefaultTimeoutMs), TestContext.Current.CancellationToken);
        dialogType.ShouldBe("confirm");
        await Expect(heading).ToBeVisibleAsync();
        await Expect(page.Locator("#title")).ToHaveValueAsync("E2E Unsaved Meet");
    }

    [Fact]
    public async Task RedirectsToLogin_WhenNotAuthenticated()
    {
        // Arrange — do NOT login
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/create");

        // Assert — should redirect to login
        await Expect(page).ToHaveURLAsync(
            new Regex("/login"),
            new PageAssertionsToHaveURLOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }
}
