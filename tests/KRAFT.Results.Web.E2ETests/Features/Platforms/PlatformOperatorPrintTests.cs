using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Platforms;

// "Prenta röð" in a meet held today with one platform and one weighed-in lifter, so one group in three lifts. window.print is replaced by a counter,
// so the page stays as it was when it asked to be printed.
public sealed class PlatformOperatorPrintTests(PlaywrightFixture fixture) : IAsyncLifetime
{
    private readonly MeetHeldToday _meet = new(fixture);

    public async ValueTask InitializeAsync()
    {
        await _meet.LogInAsync();
        await _meet.CreateAsync(
            lifters: 1,
            async () => await MeetHeldToday.EnsureAsync(await _meet.Api.PostAsync(new Uri($"/meets/{_meet.Slug}/preparation/platforms", UriKind.Relative), null)));

        (string slug, decimal limit) = _meet.ClassLimits.Single();
        WeighInCommand weighIn = new(limit - 1m, [new Opener(Discipline.Squat, 100m), new Opener(Discipline.Bench, 70m), new Opener(Discipline.Deadlift, 120m)]);
        await MeetHeldToday.EnsureAsync(await _meet.Api.PutAsJsonAsync($"/meets/{_meet.Slug}/preparation/weigh-in/{slug}", weighIn));
    }

    public ValueTask DisposeAsync() => _meet.DisposeAsync();

    [Fact]
    public async Task PrintingTheOrder_GivesAnA4PortraitPagePerSheet()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);

        // Act
        byte[] pdf = await page.PdfAsync(new PagePdfOptions { PreferCSSPageSize = true });

        // Assert
        string document = Encoding.Latin1.GetString(pdf);
        Regex.Count(document, @"/Type\s*/Page\b").ShouldBe(3);
        document.ShouldMatch(@"/MediaBox\s*\[0 0 59[45](\.\d+)? 84[12](\.\d+)?\]");
    }

    [Fact]
    public async Task PrintingTheOrder_LaysOutTheSheetAlone_AtTheTopOfThePage()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);

        // Act
        await page.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Media.Print });

        // Assert
        (await CountBoxesAsync(page, "nav.meet-bar")).ShouldBe(0);
        (await CountBoxesAsync(page, ".op-header")).ShouldBe(0);
        LocatorBoundingBoxResult sheet = (await page.Locator(".op-print").First.BoundingBoxAsync())!;
        sheet.X.ShouldBe(0);
        sheet.Y.ShouldBeLessThan(30);
        sheet.Width.ShouldBe(page.ViewportSize!.Width);
    }

    [Fact]
    public async Task TheSheet_IsNotShownOnScreen()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;

        // Act
        await PressPrintAsync(page);

        // Assert
        await Expect(page.Locator(".op-print").First).ToBeHiddenAsync();
    }

    [Fact]
    public async Task AfterPrinting_ThePagePrintsAsAnyPage()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);

        // Act
        await page.EvaluateAsync("() => window.dispatchEvent(new Event('afterprint'))");

        // Assert
        await page.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Media.Print });
        await Expect(page.Locator("nav.meet-bar")).ToBeVisibleAsync();
        await Expect(page.Locator(".op-print").First).ToBeHiddenAsync();
    }

    [Fact]
    public async Task LeavingThePage_RemovesThePrintRules()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);

        // Act
        await page.Locator("nav.meet-bar a", new PageLocatorOptions { HasTextString = "Statíf" }).ClickAsync();

        // Assert
        await Expect(page.Locator(".op-root")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Media.Print });
        await Expect(page.Locator("nav.meet-bar")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task PrintingTheOrder_WorksWhileThePagesConnectionIsDown()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenPlatformAsync(page);
        await page.EvaluateAsync("() => document.querySelector('.op-root').setAttribute('data-circuit-off', '')");

        // Act
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Prenta röð" })
            .ClickAsync(new LocatorClickOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        await page.WaitForFunctionAsync("() => window.printCalls === 1", null, new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });
        byte[] pdf = await page.PdfAsync(new PagePdfOptions { PreferCSSPageSize = true });
        Regex.Count(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page\b").ShouldBe(3);
    }

    [Fact]
    public async Task ASheetLongerThanAPage_RepeatsItsHeadingsAndSplitsNoRow()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);

        // Act
        await page.EvaluateAsync("""
            () => {
                const rows = document.querySelector('.op-print tbody');
                const row = rows.querySelector('tr');
                for (let added = 0; added < 59; added++) { rows.appendChild(row.cloneNode(true)); }
            }
            """);
        byte[] pdf = await page.PdfAsync(new PagePdfOptions { PreferCSSPageSize = true });

        // Assert
        Regex.Count(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page\b").ShouldBeGreaterThan(3);
        await page.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Media.Print });
        await Expect(page.Locator(".op-print thead").First).ToHaveCSSAsync("display", "table-header-group");
        await Expect(page.Locator(".op-print thead").First).ToHaveCSSAsync("break-inside", "avoid");
        await Expect(page.Locator(".op-print tbody tr").First).ToHaveCSSAsync("break-inside", "avoid");
    }

    // How many boxes the first match takes in the layout: none when it or an ancestor is display: none, and still one
    // when it is only invisible.
    private static Task<int> CountBoxesAsync(IPage page, string selector) =>
        page.Locator(selector).First.EvaluateAsync<int>("element => element.getClientRects().length");

    private async Task PressPrintAsync(IPage page)
    {
        await OpenPlatformAsync(page);
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Prenta röð" }).ClickAsync();
        await page.WaitForFunctionAsync("() => window.printCalls === 1", null, new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    private async Task OpenPlatformAsync(IPage page)
    {
        await page.AddInitScriptAsync("""
            window.print = () => { window.printCalls = (window.printCalls || 0) + 1; };
            const add = EventTarget.prototype.addEventListener;
            EventTarget.prototype.addEventListener = function (type, ...rest) {
                add.call(this, type, ...rest);
                if (type === 'click' && this.classList?.contains('op-print-button')) { window.printListening = true; }
            };
            """);
        await fixture.LoginAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{fixture.BaseUrl}/meets/{_meet.Slug}/platforms/1");

        // The print script listens for the press shortly after the button appears.
        await page.WaitForFunctionAsync("() => window.printListening === true", null, new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }
}
