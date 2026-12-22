using System.Text.RegularExpressions;

using KRAFT.Results.Tests.Shared;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Clubs;

public class ClubDetailsTests(PlaywrightFixture fixture)
{
    private const int MaxSearchAttempts = 20;

    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task LoadsClubDetails()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await page.GotoAsync($"{_fixture.BaseUrl}/teams/{TestSeedConstants.Club.Slug}");

        ILocator heading = page.Locator("h1").First;
        await Expect(heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await Expect(heading).Not.ToBeEmptyAsync(new LocatorAssertionsToBeEmptyOptions { Timeout = PageConstants.DefaultTimeoutMs });

        ILocator membersHeading = page.Locator("h2", new PageLocatorOptions { HasText = "Meðlimir" });
        await Expect(membersHeading).ToHaveTextAsync(new Regex(@"^Meðlimir \(\d+\)$"), new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task Search_ShowsMatchingMemberLinkingToAthletePage()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.GotoAsync($"{_fixture.BaseUrl}/teams/{TestSeedConstants.Club.Slug}");
        ILocator member = page.Locator(".member-row a.member-name", new PageLocatorOptions
        {
            HasText = $"{TestSeedConstants.Athlete.FirstName} {TestSeedConstants.Athlete.LastName}",
        });

        // Act
        await SearchUntilAsync(page, TestSeedConstants.Athlete.FirstName.ToUpperInvariant(), member);

        // Assert
        await Expect(member).ToHaveAttributeAsync("href", $"/athletes/{TestSeedConstants.Athlete.Slug}");
        await Expect(member.Locator("xpath=ancestor::li[1]").Locator(".member-meets")).ToHaveTextAsync(new Regex(@"^\d+ mót$"));
    }

    [Fact]
    public async Task Search_ShowsNoMatchMessage_WhenNoMemberMatches()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.GotoAsync($"{_fixture.BaseUrl}/teams/{TestSeedConstants.Club.Slug}");
        ILocator noMatch = page.Locator(".empty-state", new PageLocatorOptions { HasText = "Enginn meðlimur fannst." });

        // Act
        await SearchUntilAsync(page, "zzzznonexistent", noMatch);

        // Assert
        await Expect(page.Locator(".member-row")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task MemberList_DoesNotScrollPageSideways_OnPhone()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(390, 844);

        // Act
        await page.GotoAsync($"{_fixture.BaseUrl}/teams/{TestSeedConstants.Club.Slug}");
        await Expect(page.GetByLabel("Leita að meðlimi")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        int overflow = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        overflow.ShouldBeLessThanOrEqualTo(0);
    }

    [Fact]
    public async Task Season_ListsClubMeetsOpeningToClubLifters()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.GotoAsync($"{_fixture.BaseUrl}/teams/{TestSeedConstants.Club.Slug}/{TestDataSeeder.SeededMeetYear}");
        ILocator firstMeet = page.Locator(".season-meet").First;
        await Expect(firstMeet).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await firstMeet.Locator("summary").ClickAsync();

        // Assert
        await Expect(page.Locator("#club-season-heading")).ToHaveTextAsync($"Tímabilið {TestDataSeeder.SeededMeetYear}");
        await Expect(firstMeet.Locator(".season-meet-table tbody tr").First).ToBeVisibleAsync();
        await Expect(firstMeet.Locator("a.season-meet-link")).ToHaveTextAsync("Öll úrslit mótsins");
    }

    [Fact]
    public async Task Season_DoesNotScrollPageSideways_OnPhone()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(390, 844);
        await page.GotoAsync($"{_fixture.BaseUrl}/teams/{TestSeedConstants.Club.Slug}/{TestDataSeeder.SeededMeetYear}");
        ILocator firstMeet = page.Locator(".season-meet").First;
        await Expect(firstMeet).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await firstMeet.Locator("summary").ClickAsync();
        await Expect(firstMeet.Locator(".season-meet-table")).ToBeVisibleAsync();

        // Assert
        await Expect(firstMeet.Locator(".season-meet-table thead th.col-optional")).ToBeHiddenAsync();
        int overflow = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        overflow.ShouldBeLessThanOrEqualTo(0);
    }

    // The search box is rendered before the page becomes interactive; a value typed before then
    // is dropped when the interactive render replaces it, so typing is repeated until it takes effect.
    private static async Task SearchUntilAsync(IPage page, string query, ILocator expected)
    {
        ILocator searchInput = page.GetByLabel("Leita að meðlimi");
        await Expect(searchInput).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        for (int attempt = 0; attempt < MaxSearchAttempts; attempt++)
        {
            await searchInput.FillAsync(string.Empty);
            await searchInput.FillAsync(query);

            try
            {
                await Expect(expected.First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 1_000 });
                return;
            }
            catch (PlaywrightAssertionException)
            {
                // Not interactive yet; type again.
            }
        }

        await Expect(expected.First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }
}
