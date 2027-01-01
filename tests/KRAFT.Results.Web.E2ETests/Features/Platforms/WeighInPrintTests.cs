using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;

using KRAFT.Results.Contracts.Platforms;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Platforms;

// "Prenta vigtunarlista" in a meet held today. window.print is replaced by a counter, so the page stays as it was when it
// asked to be printed.
public sealed class WeighInPrintTests(PlaywrightFixture fixture) : IAsyncLifetime
{
    private const int FullGroup = 14;

    private readonly MeetHeldToday _meet = new(fixture);

    public async ValueTask InitializeAsync() => await _meet.LogInAsync();

    public async ValueTask DisposeAsync() => await _meet.DisposeAsync();

    [Fact]
    public async Task ASessionWithTwoFullGroups_PrintsOnOneA4PortraitPage()
    {
        // Arrange
        await _meet.CreateAsync(lifters: 2 * FullGroup);
        MeetWeighIn weighIn = await ReadAsync();
        weighIn.Groups.Select(g => g.Lifters.Count).ShouldBe([FullGroup, FullGroup]);
        await TypeWeighInStartAsync();
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);
        await Expect(page.Locator(".ws-sheet tr")).ToHaveCountAsync(2 * FullGroup);

        // Act
        byte[] pdf = await page.PdfAsync(new PagePdfOptions { PreferCSSPageSize = true });

        // Assert
        string document = Encoding.Latin1.GetString(pdf);
        Regex.Count(document, @"/Type\s*/Page\b").ShouldBe(1);
        document.ShouldMatch(@"/MediaBox\s*\[0 0 59[45](\.\d+)? 84[12](\.\d+)?\]");
    }

    [Fact]
    public async Task TwoSessions_PrintOnExactlyTwoPages()
    {
        // Arrange
        await _meet.CreateAsync(lifters: 2 * FullGroup);
        await TypeWeighInStartAsync();
        WeighInGroup second = (await ReadAsync()).Groups[1];
        MeetPreparation preparation = await PreparationAsync();
        await MeetHeldToday.EnsureAsync(await _meet.Api.PutAsJsonAsync(
            $"/meets/{_meet.Slug}/preparation/groups/{second.GroupId}",
            new ChangeGroupCommand(preparation.Platforms.Single().PlatformId, SessionId: null),
            TestContext.Current.CancellationToken));
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);
        await Expect(page.Locator(".ws-sheet")).ToHaveCountAsync(2);

        // Act
        byte[] pdf = await page.PdfAsync(new PagePdfOptions { PreferCSSPageSize = true });

        // Assert
        Regex.Count(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page\b").ShouldBe(2);
    }

    [Fact]
    public async Task ARow_IsNotSplitBetweenPages()
    {
        // Arrange
        await _meet.CreateAsync(lifters: 1);
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await PressPrintAsync(page);

        // Act
        await page.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Media.Print });

        // Assert
        (await page.Locator(".ws-sheet tr").EvaluateAsync<string>("row => getComputedStyle(row).breakInside")).ShouldBe("avoid");
        (await page.Locator(".ws-group").EvaluateAsync<string>("heading => getComputedStyle(heading).breakAfter")).ShouldBe("avoid");
    }

    [Fact]
    public async Task Printing_LeavesTheTypedTextInTheOpenForm_AndTheFocusOnTheButton()
    {
        // Arrange
        await _meet.CreateAsync(lifters: 1);
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenAsync(page);
        ILocator bodyWeight = page.Locator("form.wi-form input[aria-label='Líkamsþyngd']");
        await Expect(bodyWeight).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.Keyboard.TypeAsync("81,5");
        ILocator button = page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Prenta vigtunarlista" });

        // Act
        await ClickAndWaitForPrintAsync(page);

        // Assert
        await Expect(button).ToBeFocusedAsync();
        await Expect(bodyWeight).ToHaveValueAsync("81,5");
    }

    private static async Task ClickAndWaitForPrintAsync(IPage page)
    {
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Prenta vigtunarlista" }).ClickAsync();
        await page.WaitForFunctionAsync("() => window.printCalls === 1", null, new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    private async Task OpenAsync(IPage page)
    {
        await page.AddInitScriptAsync("window.print = () => { window.printCalls = (window.printCalls || 0) + 1; };");
        await fixture.LoginAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{fixture.BaseUrl}/meets/{_meet.Slug}/weigh-in");

        // Open once the page's script has loaded, so the button's handler is attached.
        await Expect(page.Locator("form.wi-form input").First).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    private async Task PressPrintAsync(IPage page)
    {
        await OpenAsync(page);
        await ClickAndWaitForPrintAsync(page);
    }

    private async Task<MeetWeighIn> ReadAsync() =>
        (await _meet.Api.GetFromJsonAsync<MeetWeighIn>($"/meets/{_meet.Slug}/preparation/weigh-in", TestContext.Current.CancellationToken))!;

    private async Task<MeetPreparation> PreparationAsync() =>
        (await _meet.Api.GetFromJsonAsync<MeetPreparation>($"/meets/{_meet.Slug}/preparation", TestContext.Current.CancellationToken))!;

    // With a typed start the sheet has its time lines, which is its tallest heading.
    private async Task TypeWeighInStartAsync()
    {
        PreparationSession session = (await PreparationAsync()).Sessions.Single();
        await MeetHeldToday.EnsureAsync(await _meet.Api.PutAsJsonAsync(
            $"/meets/{_meet.Slug}/preparation/sessions/{session.SessionId}",
            new ChangeSessionCommand(session.Day, new TimeOnly(9, 0)),
            TestContext.Current.CancellationToken));
    }
}
