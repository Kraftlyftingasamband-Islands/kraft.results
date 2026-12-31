using System.Globalization;
using System.IO.Compression;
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
    private const int LongerThanAPage = 20;
    private const int HeadingRows = 2;

    // 10 mm in CSS pixels, the unit Chromium draws the page in.
    private const double LifterRowHeight = 10 * 96 / 25.4;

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
        await _meet.CreateAsync(lifters: LongerThanAPage, beforeTheDay: RemoveTheGroupsAsync);
        (await ReadAsync()).Unplaced.Count.ShouldBe(LongerThanAPage);
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);
        await Expect(page.Locator(".rs-lifters tbody tr")).ToHaveCountAsync(LongerThanAPage);

        // Act
        byte[] pdf = await page.PdfAsync(new PagePdfOptions { PreferCSSPageSize = true });
        await page.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Media.Print });

        // Assert
        List<List<double>> pages = TableRowHeights(pdf);
        pages.Count.ShouldBe(2);
        pages.ShouldAllBe(rows => rows.Count > HeadingRows && rows.Take(HeadingRows).All(height => height < LifterRowHeight / 2));
        List<double> lifterRows = [.. pages.SelectMany(rows => rows.Skip(HeadingRows))];
        lifterRows.Count.ShouldBe(LongerThanAPage);
        lifterRows.ShouldAllBe(height => Math.Abs(height - LifterRowHeight) < 1.5);

        // Chromium splits only a row with a name on several lines, so the rule itself is read too.
        (await page.Locator(".rs-lifters tbody tr").First.EvaluateAsync<string>("row => getComputedStyle(row).breakInside")).ShouldBe("avoid");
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

    // The heights of the table's rows on each page, top to bottom: Chromium draws the table's left border as one filled
    // rectangle per row, 1 pixel wide at the left edge of the sheet.
    private static List<List<double>> TableRowHeights(byte[] pdf)
    {
        List<List<double>> pages = [];

        foreach (Match stream in Regex.Matches(Encoding.Latin1.GetString(pdf), @"/FlateDecode\s*/Length \d+>>\s*stream\r?\n(.*?)endstream", RegexOptions.Singleline))
        {
            using ZLibStream inflated = new(new MemoryStream(Encoding.Latin1.GetBytes(stream.Groups[1].Value)), CompressionMode.Decompress);
            using StreamReader reader = new(inflated, Encoding.Latin1);
            MatchCollection borders = Regex.Matches(reader.ReadToEnd(), @"^0 [\d.]+ 1 ([\d.]+) re$", RegexOptions.Multiline);

            if (borders.Count > 0)
            {
                pages.Add([.. borders.Select(b => double.Parse(b.Groups[1].Value, CultureInfo.InvariantCulture))]);
            }
        }

        return pages;
    }

    private async Task RemoveTheGroupsAsync()
    {
        IReadOnlyList<RackGroup> groups = (await ReadAsync()).Groups;

        // Only a group without lifters can be removed.
        await MeetHeldToday.EnsureAsync(await _meet.Api.PutAsJsonAsync(
            $"/meets/{_meet.Slug}/preparation/lifters/group",
            new MoveLiftersCommand([.. groups.SelectMany(g => g.Lifters).Select(l => l.AthleteSlug)], GroupId: null),
            TestContext.Current.CancellationToken));

        foreach (RackGroup group in groups)
        {
            await MeetHeldToday.EnsureAsync(await _meet.Api.DeleteAsync(
                new Uri($"/meets/{_meet.Slug}/preparation/groups/{group.GroupId}", UriKind.Relative),
                TestContext.Current.CancellationToken));
        }
    }

    private async Task OpenAsync(IPage page)
    {
        await page.AddInitScriptAsync("window.print = () => { window.printCalls = (window.printCalls || 0) + 1; };");
        await fixture.LoginAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{fixture.BaseUrl}/meets/{_meet.Slug}/racks");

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
