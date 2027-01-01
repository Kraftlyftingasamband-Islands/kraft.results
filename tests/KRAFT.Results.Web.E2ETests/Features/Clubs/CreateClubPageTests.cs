using Microsoft.Playwright;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Clubs;

public class CreateClubPageTests(PlaywrightFixture fixture)
{
    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task DisplaysCreateClubForm_WhenLoggedInAsAdmin()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await _fixture.LoginAsync(page);

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/teams/create");

        ILocator heading = page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Nýtt félag" });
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
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/teams/create");

        ILocator heading = page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Nýtt félag" });
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        ILocator nafnLabel = page.GetByText("Nafn", new PageGetByTextOptions { Exact = true });
        await Expect(nafnLabel).ToBeVisibleAsync();

        ILocator skammstofunLabel = page.GetByText("Skammstöfun", new PageGetByTextOptions { Exact = true });
        await Expect(skammstofunLabel).ToBeVisibleAsync();

        ILocator fulltNafnLabel = page.GetByText("Fullt nafn", new PageGetByTextOptions { Exact = true });
        await Expect(fulltNafnLabel).ToBeVisibleAsync();

        ILocator landLabel = page.GetByText("Land", new PageGetByTextOptions { Exact = true });
        await Expect(landLabel).ToBeVisibleAsync();
    }

    [Fact]
    public async Task DisplaysCreateClubButton_OnClubsIndex_WhenLoggedInAsAdmin()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await _fixture.LoginAsync(page);

        // Act
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/teams");

        ILocator createTeamLink = page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Stofna félag" });
        await Expect(createTeamLink).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(createTeamLink).ToBeVisibleAsync();
    }

    [Fact]
    public async Task NavigatesToCreateClubPage_WhenButtonClicked()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        await _fixture.LoginAsync(page);

        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/teams");

        ILocator createTeamLink = page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Stofna félag" });
        await Expect(createTeamLink).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await createTeamLink.ClickAsync();

        // Assert
        await Expect(page).ToHaveURLAsync(
            new System.Text.RegularExpressions.Regex("/teams/create$"),
            new PageAssertionsToHaveURLOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }
}
