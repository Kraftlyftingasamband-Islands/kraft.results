using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Platforms;

// "Prenta eyðublað" in a meet held today. window.print is replaced by a counter, so the page stays as it was when it
// asked to be printed.
public sealed class RackPrintTests(PlaywrightFixture fixture) : IAsyncLifetime
{
    private const int FullGroup = 14;
    private const int FullBenchPressGroup = 20;

    private readonly MeetHeldToday _meet = new(fixture);

    public async ValueTask InitializeAsync() => await _meet.LogInAsync();

    public async ValueTask DisposeAsync() => await _meet.DisposeAsync();

    [Fact]
    public async Task AFullGroupWithBothLifts_PrintsOnOneA4LandscapePage()
    {
        // Arrange
        await _meet.CreateAsync(lifters: FullGroup);
        (await ReadAsync()).Groups.Select(g => g.Lifters.Count).ShouldBe([FullGroup]);
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);
        await Expect(page.Locator(".rs-lifters tbody tr")).ToHaveCountAsync(FullGroup);

        // Act
        byte[] pdf = await page.PdfAsync(new PagePdfOptions { PreferCSSPageSize = true });

        // Assert
        string document = Encoding.Latin1.GetString(pdf);
        Regex.Count(document, @"/Type\s*/Page\b").ShouldBe(1);
        document.ShouldMatch(@"/MediaBox\s*\[0 0 84[12](\.\d+)? 59[45](\.\d+)?\]");
    }

    [Fact]
    public async Task AFullBenchPressGroup_PrintsOnOnePage()
    {
        // Arrange
        List<MeetTypeSummary> types = (await _meet.Api.GetFromJsonAsync<List<MeetTypeSummary>>("/meets/types", TestContext.Current.CancellationToken))!;
        await _meet.CreateAsync(lifters: FullBenchPressGroup, meetTypeId: types.Single(t => t.Disciplines is ["Bench"]).Id);
        (await ReadAsync()).Groups.Select(g => g.Lifters.Count).ShouldBe([FullBenchPressGroup]);
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);
        await Expect(page.Locator(".rs-lifters tbody tr")).ToHaveCountAsync(FullBenchPressGroup);

        // Act
        byte[] pdf = await page.PdfAsync(new PagePdfOptions { PreferCSSPageSize = true });

        // Assert
        Regex.Count(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page\b").ShouldBe(1);
    }

    [Fact]
    public async Task TwoGroups_PrintOnExactlyTwoPages()
    {
        // Arrange
        await _meet.CreateAsync(lifters: 2 * FullGroup);
        (await ReadAsync()).Groups.Select(g => g.Lifters.Count).ShouldBe([FullGroup, FullGroup]);
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);
        await Expect(page.Locator(".rs-sheet")).ToHaveCountAsync(2);

        // Act
        byte[] pdf = await page.PdfAsync(new PagePdfOptions { PreferCSSPageSize = true });

        // Assert
        Regex.Count(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page\b").ShouldBe(2);
    }

    [Fact]
    public async Task ALongSheet_RepeatsTheColumnHeadings_AndDoesNotSplitARow()
    {
        // Arrange
        await _meet.CreateAsync(lifters: 1);
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);

        // Act
        await page.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Media.Print });

        // Assert
        ILocator head = page.Locator(".rs-lifters thead");
        (await head.EvaluateAsync<string>("head => getComputedStyle(head).display")).ShouldBe("table-header-group");
        (await head.EvaluateAsync<string>("head => getComputedStyle(head).breakInside")).ShouldBe("avoid");
        (await page.Locator(".rs-lifters tbody tr").EvaluateAsync<string>("row => getComputedStyle(row).breakInside")).ShouldBe("avoid");
    }

    [Fact]
    public async Task Printing_LeavesTheSearchText_AndTheFocusOnTheButton()
    {
        // Arrange
        await _meet.CreateAsync(lifters: 1);
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenAsync(page);
        ILocator search = page.GetByRole(AriaRole.Combobox, new PageGetByRoleOptions { Name = "Rásnúmer eða nafn" });
        await search.FillAsync("Pall");

        // Act
        await ClickAndWaitForPrintAsync(page);

        // Assert
        await Expect(page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Prenta eyðublað" })).ToBeFocusedAsync();
        await Expect(search).ToHaveValueAsync("Pall");
    }

    private static async Task ClickAndWaitForPrintAsync(IPage page)
    {
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Prenta eyðublað" }).ClickAsync();
        await page.WaitForFunctionAsync("() => window.printCalls === 1", null, new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    private async Task OpenAsync(IPage page)
    {
        await page.AddInitScriptAsync("window.print = () => { window.printCalls = (window.printCalls || 0) + 1; };");
        await fixture.LoginAsync(page);
        await page.GotoAsync($"{fixture.BaseUrl}/meets/{_meet.Slug}/racks");

        // The rows are on the page once it is interactive, as it is not rendered before that.
        await Expect(page.Locator("[data-rack-lifter]").First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    private async Task PressPrintAsync(IPage page)
    {
        await OpenAsync(page);
        await ClickAndWaitForPrintAsync(page);
    }

    private async Task<MeetRacks> ReadAsync() =>
        (await _meet.Api.GetFromJsonAsync<MeetRacks>($"/meets/{_meet.Slug}/preparation/racks", TestContext.Current.CancellationToken))!;
}
