using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Platforms;

// The operator screen's keys in a meet held today with one platform and one weighed-in lifter, or two where a test
// needs them.
public sealed class PlatformOperatorKeyboardTests(PlaywrightFixture fixture) : IAsyncLifetime
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

#pragma warning disable CA5400 // Cert revocation check not needed in E2E tests
    private readonly HttpClient _api = new(new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
    })
    {
        Timeout = TimeSpan.FromSeconds(30),
    };
#pragma warning restore CA5400

    private readonly List<string> _athleteSlugs = [];
    private string? _meetSlug;

    public async ValueTask InitializeAsync()
    {
        _api.BaseAddress = new Uri(fixture.ApiBaseUrl);
        HttpResponseMessage login = await _api.PostAsJsonAsync("/users/login", new LoginCommand(TestSeedConstants.User.Username, TestSeedConstants.User.Password));
        await EnsureAsync(login);
        AuthenticatedResponse auth = (await login.Content.ReadFromJsonAsync<AuthenticatedResponse>())!;
        _api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_meetSlug is not null)
            {
                MeetDetails meet = (await _api.GetFromJsonAsync<MeetDetails>($"/meets/{_meetSlug}"))!;
                List<MeetParticipation> participations = await _api.GetFromJsonAsync<List<MeetParticipation>>($"/meets/{_meetSlug}/participations") ?? [];

                foreach (MeetParticipation participation in participations)
                {
                    await _api.DeleteAsync(new Uri($"/meets/{meet.MeetId}/participants/{participation.ParticipationId}", UriKind.Relative));
                }

                await _api.DeleteAsync(new Uri($"/meets/{_meetSlug}", UriKind.Relative));
            }

            foreach (string slug in _athleteSlugs)
            {
                await _api.DeleteAsync(new Uri($"/athletes/{slug}", UriKind.Relative));
            }
        }
        finally
        {
            _api.Dispose();
        }
    }

    [Fact]
    public async Task Enter_SavesTheWeight_AndClosesTheField()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        ILocator field = await OpenFieldAsync(page);
        await field.FillAsync("102,5");

        // Act
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await Expect(page.Locator("input[data-table-weight]")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        (await ReadPlatformAsync()).Table.Single().Attempts[0].Weight.ShouldBe(102.5m);
        await Expect(page.Locator("button.op-at-edit").First).ToBeFocusedAsync();
    }

    [Fact]
    public async Task Escape_ClosesTheField_AndSavesNothing()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        ILocator field = await OpenFieldAsync(page);
        await field.FillAsync("102,5");

        // Act
        await page.Keyboard.PressAsync("Escape");

        // Assert
        await Expect(page.Locator("input[data-table-weight]")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator("button.op-at-edit").First).ToBeFocusedAsync();
        (await ReadPlatformAsync()).Table.Single().Attempts[0].Weight.ShouldBe(100m);
    }

    [Fact]
    public async Task G_InAnOpenField_MarksTheLift()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        await BarReadyAsync(page);
        await OpenFieldAsync(page);

        // Act
        await page.Keyboard.PressAsync("g");

        // Assert
        await Expect(page.Locator("input[data-table-weight]")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        (await ReadPlatformAsync()).Table.Single().Attempts[0].Good.ShouldBe(true);
    }

    [Fact]
    public async Task G_BeforeTheBarIsReady_MarksNothing_AndLeavesAnOpenFieldAsItWas()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        ILocator field = await OpenFieldAsync(page);
        string value = await field.InputValueAsync();

        // Act
        await page.Keyboard.PressAsync("g");
        await page.WaitForTimeoutAsync(1500);

        // Assert
        await Expect(field).ToHaveValueAsync(value);
        (await ReadPlatformAsync()).Table.Single().Attempts[0].Good.ShouldBeNull();
    }

    [Fact]
    public async Task O_InATypedField_AfterTheBarIsReady_IsTypedAndMarksNothing()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        await BarReadyAsync(page);
        ILocator field = await OpenFieldAsync(page);
        await page.Keyboard.TypeAsync("10");

        // Act
        await page.Keyboard.PressAsync("o");
        await page.WaitForTimeoutAsync(1500);

        // Assert
        await Expect(field).ToHaveValueAsync("10o");
        (await ReadPlatformAsync()).Table.Single().Attempts[0].Good.ShouldBeNull();
    }

    [Fact]
    public async Task CtrlZ_TakesBackTheLastAction_InAnUntouchedField()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        await page.Locator(".op-start").ClickAsync();
        await Expect(page.Locator(".op-start")).ToContainTextAsync("Lyfta hafin", new LocatorAssertionsToContainTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await OpenFieldAsync(page);

        // Act
        await page.Keyboard.PressAsync("Control+z");

        // Assert
        await Expect(page.Locator(".op-start")).ToContainTextAsync("Stöng tilbúin", new LocatorAssertionsToContainTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        (await ReadPlatformAsync()).Clock.ShouldBeNull();
    }

    [Fact]
    public async Task CtrlZ_DoesNotTakeBackTheLastAction_AfterTyping()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        await page.Locator(".op-start").ClickAsync();
        await Expect(page.Locator(".op-start")).ToContainTextAsync("Lyfta hafin", new LocatorAssertionsToContainTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        ILocator field = await OpenFieldAsync(page);
        await page.Keyboard.TypeAsync("1");

        // Act
        await page.Keyboard.PressAsync("Control+z");
        await page.WaitForTimeoutAsync(1500);

        // Assert
        await Expect(page.Locator(".op-start")).ToContainTextAsync("Lyfta hafin");
        (await ReadPlatformAsync()).Clock.ShouldNotBeNull();
        await Expect(field).ToBeVisibleAsync();
    }

    [Fact]
    public async Task CtrlZ_TakesBackTheLastAction_InTheNextLiftersUntouchedField_AfterATypedFieldWasSaved()
    {
        // Arrange
        _meetSlug = await TodayMeetAsync(lifters: 2);
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        ILocator cards = page.Locator("section[aria-label='Næsta þyngd'] input[data-weight]");
        await page.Locator(".op-good").ClickAsync();
        await Expect(cards).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.Locator(".op-good").ClickAsync();
        await Expect(cards).ToHaveCountAsync(2, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await cards.First.FillAsync("105");
        await cards.First.PressAsync("Enter");
        await Expect(cards).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await cards.First.FocusAsync();

        // Act
        await page.Keyboard.PressAsync("Control+z");

        // Assert
        await Expect(cards).ToHaveCountAsync(2, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task SkippingFromTheDialog_FocusesTheLiftersNextWeightField_WithItsTextSelected()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        await page.Locator(".op-table .op-link").First.ClickAsync();

        // Act
        await page.Locator(".op-dialog-actions button", new PageLocatorOptions { HasTextString = "Sleppa tilraun" }).ClickAsync();

        // Assert
        ILocator field = page.Locator("section[aria-label='Næsta þyngd'] input[data-weight]");
        await Expect(field).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = PageConstants.DefaultTimeoutMs });
        (await field.EvaluateAsync<string>("input => input.value.substring(input.selectionStart, input.selectionEnd)")).ShouldBe("100,0");
        await Expect(page.Locator("dialog[open]")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Enter_InAnAttemptFieldOfTheDialog_SavesThatFieldOnly()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        await BarReadyAsync(page);
        await OpenFieldAsync(page);
        await page.Keyboard.PressAsync("g");
        await Expect(page.Locator("input[data-table-weight]")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.Locator(".op-table .op-link").First.ClickAsync();
        ILocator benchOpener = page.Locator("input[aria-label='Bekkpressa, opnun']");
        await benchOpener.FillAsync("60");
        ILocator attempt = page.Locator("input[aria-label='Þyngd 1. tilraunar']");
        await attempt.FillAsync("102,5");

        // Act
        await attempt.PressAsync("Enter");

        // Assert
        await Expect(page.Locator("dialog[open]")).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        PlatformTableRow row = await WaitForRowAsync(r => r.Marked.Any(m => m.Weight == 102.5m));
        row.Openers.Single(o => o.Discipline == Discipline.Bench).Weight.ShouldBe(70m);
    }

    [Fact]
    public async Task Enter_InAnOpenerFieldOfTheDialog_SavesThatFieldOnly()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        await OpenFieldAsync(page);
        await page.Locator(".op-table .op-link").First.ClickAsync();
        ILocator benchOpener = page.Locator("input[aria-label='Bekkpressa, opnun']");
        await benchOpener.FillAsync("60");

        // Act
        await benchOpener.PressAsync("Enter");

        // Assert
        PlatformTableRow row = await WaitForRowAsync(r => r.Openers.Any(o => o.Discipline == Discipline.Bench && o.Weight == 60m));
        row.Attempts[0].Weight.ShouldBe(100m);
        await Expect(page.Locator("dialog[open]")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task G_TypedInTheDialog_MarksNothing()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        await OpenFieldAsync(page);
        await page.Locator(".op-table .op-link").First.ClickAsync();
        ILocator benchOpener = page.Locator("input[aria-label='Bekkpressa, opnun']");
        await benchOpener.FillAsync(string.Empty);

        // Act
        await benchOpener.PressAsync("g");

        // Assert
        await Expect(benchOpener).ToHaveValueAsync("g");
        (await ReadPlatformAsync()).Table.Single().Attempts[0].Good.ShouldBeNull();
    }

    [Fact]
    public async Task ThreeAndTheArrows_ChooseAPosition_AndFocusFollows()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        ILocator positions = await OpenPositionChoiceAsync(page);

        // Act
        await page.Keyboard.PressAsync("3");
        await ExpectChosenAsync(positions, 2);
        await page.Keyboard.PressAsync("ArrowRight");
        await ExpectChosenAsync(positions, 3);
        await page.Keyboard.PressAsync("ArrowRight");

        // Assert
        await ExpectChosenAsync(positions, 0);
        await page.Keyboard.PressAsync("ArrowLeft");
        await ExpectChosenAsync(positions, 3);
    }

    [Fact]
    public async Task Enter_OnAPositionPicture_SavesNothing_AndKeepsTheDialogOpen()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        ILocator positions = await OpenPositionChoiceAsync(page);
        await page.Keyboard.PressAsync("3");
        await ExpectChosenAsync(positions, 2);

        // Act
        await page.Keyboard.PressAsync("Enter");
        await page.Keyboard.PressAsync("ArrowUp");
        await page.Keyboard.PressAsync("ArrowDown");
        await page.WaitForTimeoutAsync(1500);

        // Assert
        await ExpectChosenAsync(positions, 2);
        await Expect(page.Locator("dialog[open]")).ToHaveCountAsync(1);
        (await ReadPlatformAsync()).Table.Single().Settings.SquatRackPosition.ShouldBeNull();
    }

    [Fact]
    public async Task OneToFour_InTheHeightField_OnlyType()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        ILocator positions = await OpenPositionChoiceAsync(page);
        ILocator height = page.Locator(".op-dialog-rack input");
        await height.ClickAsync();

        // Act
        await height.PressSequentiallyAsync("4321");
        await page.WaitForTimeoutAsync(1500);

        // Assert
        await Expect(height).ToHaveValueAsync("4321");
        await Expect(positions.First).ToHaveAttributeAsync("aria-checked", "true");
    }

    [Fact]
    public async Task RackFields_KeepEveryDigit_WhenTheServersAnswersAreLate()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await DelayServerMessagesAsync(page, TimeSpan.FromMilliseconds(300));
        await OpenPlatformAsync(page);
        await page.Locator(".op-table .op-link").First.ClickAsync();
        ILocator rack = page.Locator(".op-dialog-rack");
        await rack.GetByLabel("Grein").SelectOptionAsync(nameof(Discipline.Bench));
        ILocator height = rack.GetByLabel("Hæð");
        ILocator safety = rack.GetByLabel("Öryggi");
        ILocator blocks = rack.GetByLabel("Blokkir");
        await Expect(blocks).ToBeVisibleAsync();

        // Act: enough digits that the answers to the first ones arrive while the rest are typed.
        await height.PressSequentiallyAsync("12345678", new LocatorPressSequentiallyOptions { Delay = 100 });
        await safety.PressSequentiallyAsync("23456789", new LocatorPressSequentiallyOptions { Delay = 100 });
        await blocks.PressSequentiallyAsync("34567891", new LocatorPressSequentiallyOptions { Delay = 100 });
        await page.WaitForTimeoutAsync(1500);

        // Assert
        string[] typed = [await height.InputValueAsync(), await safety.InputValueAsync(), await blocks.InputValueAsync()];
        typed.ShouldBe(["12345678", "23456789", "34567891"]);
    }

    [Fact]
    public async Task PositionKeys_DoNothing_WhileThePagesConnectionIsDown()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page);
        ILocator positions = await OpenPositionChoiceAsync(page);
        await page.EvaluateAsync("() => document.querySelector('.op-root').setAttribute('data-circuit-off', '')");

        // Act
        await page.Keyboard.PressAsync("3");
        await page.WaitForTimeoutAsync(1500);

        // Assert
        await Expect(positions.First).ToBeFocusedAsync();
        await Expect(positions.First).ToHaveAttributeAsync("aria-checked", "true");
    }

    [Fact]
    public async Task PositionButtons_StayOnOneRowWithoutKeyNumbers_OnAPhone()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await page.SetViewportSizeAsync(360, 800);
        await OpenPlatformAsync(page);

        // Act
        ILocator positions = await OpenPositionChoiceAsync(page);

        // Assert
        List<LocatorBoundingBoxResult> boxes = [];
        foreach (ILocator button in await positions.AllAsync())
        {
            boxes.Add((await button.BoundingBoxAsync())!);
        }

        boxes.Select(b => b.Y).Distinct().Count().ShouldBe(1);
        boxes.ShouldAllBe(b => b.Height >= 44);
        await Expect(page.Locator("[role=radio] kbd").First).ToBeHiddenAsync();
    }

    [Fact]
    public async Task TheUndoButton_ShortensOnlyTheName_AndStaysWithinTheHeader_OnAPhone()
    {
        // Arrange
        _meetSlug = await TodayMeetAsync(lifters: 1, lastName: $"Lyftari{Letters(32)}");
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await page.SetViewportSizeAsync(360, 800);
        await OpenPlatformAsync(page);
        ILocator button = page.Locator(".op-undo");
        float emptyHeight = (await button.BoundingBoxAsync())!.Height;

        // Act
        await page.Locator(".op-good").ClickAsync();
        ILocator parts = button.Locator(".op-undo-label > span");
        await Expect(parts.Last).ToHaveTextAsync("100,0", new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Assert
        LocatorBoundingBoxResult header = (await page.Locator(".op-header").BoundingBoxAsync())!;
        LocatorBoundingBoxResult box = (await button.BoundingBoxAsync())!;
        LocatorBoundingBoxResult action = (await parts.First.BoundingBoxAsync())!;
        LocatorBoundingBoxResult weight = (await parts.Last.BoundingBoxAsync())!;
        box.Height.ShouldBe(emptyHeight, 1);
        box.X.ShouldBeGreaterThanOrEqualTo(header.X);
        (box.X + box.Width).ShouldBeLessThanOrEqualTo(header.X + header.Width + 0.5f);
        action.X.ShouldBeGreaterThan(box.X);
        (weight.X + weight.Width).ShouldBeLessThan(box.X + box.Width);
        (await button.Locator(".op-undo-name").EvaluateAsync<bool>("name => name.scrollWidth > name.clientWidth")).ShouldBeTrue();
        await Expect(button.Locator("kbd")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task TheGroupsTable_FitsBesideTheLists_AtALaptopsWidth()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await page.SetViewportSizeAsync(1280, 800);

        // Act
        await OpenPlatformAsync(page);

        // Assert
        LocatorBoundingBoxResult table = (await page.Locator(".op-main .op-table").BoundingBoxAsync())!;
        LocatorBoundingBoxResult lists = (await page.Locator(".op-aside").BoundingBoxAsync())!;
        (table.X + table.Width).ShouldBeLessThanOrEqualTo(lists.X);
    }

    // Fails with the API's answer, so a broken setup says which step and why.
    private static async Task EnsureAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            string body = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.AbsolutePath} answered {(int)response.StatusCode}: {body}");
        }
    }

    private static string KennitalaFor(DateOnly dateOfBirth)
    {
        string middle = RandomNumberGenerator.GetInt32(0, 1000).ToString("D3", CultureInfo.InvariantCulture);
        return $"{dateOfBirth.Day:D2}{dateOfBirth.Month:D2}{dateOfBirth.Year % 100:D2}{middle}9";
    }

    private static string Letters(int count) =>
        new([.. Enumerable.Range(0, count).Select(_ => (char)('a' + RandomNumberGenerator.GetInt32(0, 26)))]);

    private static Task ExpectChosenAsync(ILocator positions, int index) =>
        Task.WhenAll(
            Expect(positions.Nth(index)).ToHaveAttributeAsync("aria-checked", "true", new LocatorAssertionsToHaveAttributeOptions { Timeout = PageConstants.DefaultTimeoutMs }),
            Expect(positions.Nth(index)).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = PageConstants.DefaultTimeoutMs }));

    // Opens the lifter's "Breyta" dialog with focus on "Bein". The keys act once the choice's script has loaded, which
    // shows when the right arrow moves focus; the left arrow then returns to "Bein".
    private static async Task<ILocator> OpenPositionChoiceAsync(IPage page)
    {
        await page.Locator(".op-table .op-link").First.ClickAsync();
        ILocator positions = page.Locator("[role=radiogroup] [role=radio]");
        await positions.First.FocusAsync();

        for (int i = 0; i < 50; i++)
        {
            await page.Keyboard.PressAsync("ArrowRight");

            if (await positions.Nth(1).EvaluateAsync<bool>("button => button === document.activeElement"))
            {
                await page.Keyboard.PressAsync("ArrowLeft");
                await ExpectChosenAsync(positions, 0);
                return positions;
            }

            await page.WaitForTimeoutAsync(100);
        }

        throw new TimeoutException("The position keys did not start.");
    }

    // Every message from the server reaches the page late, in the order it was sent.
    private static Task DelayServerMessagesAsync(IPage page, TimeSpan delay) =>
        page.RouteWebSocketAsync(new Regex("/_blazor"), socket =>
        {
            IWebSocketRoute server = socket.ConnectToServer();
            Task previous = Task.CompletedTask;
            server.OnMessage(frame => previous = SendLateAsync(socket, frame, previous, delay));
        });

    private static async Task SendLateAsync(IWebSocketRoute socket, IWebSocketFrame frame, Task previous, TimeSpan delay)
    {
        await Task.WhenAll(previous, Task.Delay(delay));

        if (frame.Text is string text)
        {
            socket.Send(text);
        }
        else
        {
            socket.Send(frame.Binary!);
        }
    }

    private static async Task BarReadyAsync(IPage page)
    {
        await page.Locator(".op-start").ClickAsync();
        await Expect(page.Locator(".op-start")).ToContainTextAsync("Lyfta hafin", new LocatorAssertionsToContainTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    // The key module focuses the field, so once it has focus the page's keys work; before that a pressed key is lost.
    private static async Task<ILocator> OpenFieldAsync(IPage page)
    {
        await page.Locator("button.op-at-edit").First.ClickAsync();
        ILocator field = page.Locator("input[data-table-weight]");
        await Expect(field).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = PageConstants.DefaultTimeoutMs });
        return field;
    }

    private async Task OpenPlatformAsync(IPage page)
    {
        _meetSlug ??= await TodayMeetAsync(lifters: 1);
        await InteractivePage.OpenInteractiveAsync(page, $"{fixture.BaseUrl}/meets/{_meetSlug}/platforms/1");
        await Expect(page.Locator(".op-start")).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    private async Task<PlatformTableRow> WaitForRowAsync(Func<PlatformTableRow, bool> saved)
    {
        for (int i = 0; i < 50; i++)
        {
            PlatformTableRow row = (await ReadPlatformAsync()).Table.Single();

            if (saved(row))
            {
                return row;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("The weight was not saved.");
    }

    private async Task<PlatformState> ReadPlatformAsync() =>
        (await _api.GetFromJsonAsync<PlatformState>($"/meets/{_meetSlug}/platforms/1"))!;

    // Registers the lifters while registration is open, closes it, draws lots, proposes groups and platforms, then moves
    // the meet to today and weighs the lifters in with squat openers of 100, 110 and so on.
    private async Task<string> TodayMeetAsync(int lifters, string? lastName = null)
    {
        HttpResponseMessage club = await _api.PostAsJsonAsync("/teams", new Contracts.Clubs.CreateClubCommand($"Pallfélag {Letters(6)}", Letters(3).ToUpperInvariant(), $"Pallfélag {Letters(8)}", TestSeedConstants.Country.Code));
        await EnsureAsync(club);
        int clubId = int.Parse(club.Headers.Location!.ToString().TrimStart('/'), CultureInfo.InvariantCulture);

        HttpResponseMessage created = await _api.PostAsJsonAsync("/meets", new CreateMeetCommand(
            $"Pallmót {Letters(8)}",
            Today.AddDays(30),
            MeetTypeId: 1,
            EndDate: Today.AddDays(30),
            RegistrationOpensOn: Today.AddDays(-1),
            AgeGroups: MeetAgeGroups.Open));
        await EnsureAsync(created);
        string meet = created.Headers.Location!.ToString().TrimStart('/');

        List<(string Slug, decimal Limit)> registered = [];
        for (int i = 0; i < lifters; i++)
        {
            string slug = await CreateLifterAsync(clubId, lastName ?? $"Lyftari{Letters(6)}");
            NominationCandidateCheck check = (await _api.GetFromJsonAsync<NominationCandidateCheck>($"/meets/{meet}/nominations/check?athlete={slug}"))!;
            NominationWeightCategoryOption weightCategory = check.Options.Single(o => o.Slug == "open").WeightCategories[0];
            await EnsureAsync(await _api.PostAsJsonAsync($"/meets/{meet}/nominations", new CreateNominationCommand(slug, "open", weightCategory.WeightCategoryId)));
            registered.Add((slug, decimal.Parse(weightCategory.Title, CultureInfo.InvariantCulture)));
        }

        await MoveMeetAsync(meet, startsInDays: 10);
        await EnsureAsync(await _api.PostAsync(new Uri($"/meets/{meet}/preparation/lots", UriKind.Relative), null));
        await EnsureAsync(await _api.PostAsync(new Uri($"/meets/{meet}/preparation/groups/proposal", UriKind.Relative), null));
        await EnsureAsync(await _api.PostAsync(new Uri($"/meets/{meet}/preparation/platforms", UriKind.Relative), null));
        await MoveMeetAsync(meet, startsInDays: 0);

        for (int i = 0; i < registered.Count; i++)
        {
            (string slug, decimal limit) = registered[i];
            WeighInCommand weighIn = new(limit - 1m, [new Opener(Discipline.Squat, 100m + (10m * i)), new Opener(Discipline.Bench, 70m), new Opener(Discipline.Deadlift, 120m)]);
            await EnsureAsync(await _api.PutAsJsonAsync($"/meets/{meet}/preparation/weigh-in/{slug}", weighIn));
        }

        return meet;
    }

    private async Task MoveMeetAsync(string meet, int startsInDays)
    {
        MeetDetails details = (await _api.GetFromJsonAsync<MeetDetails>($"/meets/{meet}"))!;
        UpdateMeetCommand command = new(
            details.Title,
            Today.AddDays(startsInDays),
            details.MeetTypeId,
            EndDate: Today.AddDays(startsInDays),
            RegistrationOpensOn: Today.AddDays(startsInDays - 30),
            AgeGroups: details.AgeGroups);
        await EnsureAsync(await _api.PutAsJsonAsync($"/meets/{meet}", command));
    }

    // An adult lifter of the club for two years, with a kennitala that matches the date of birth.
    private async Task<string> CreateLifterAsync(int clubId, string lastName)
    {
        DateOnly born = new DateOnly(1970, 1, 1).AddDays(RandomNumberGenerator.GetInt32(0, 25 * 365));
        string firstName = $"Pall{Letters(6)}";
        CreateAthleteCommand command = new(firstName, lastName, TestSeedConstants.Country.Code, clubId, born, "m", Today.AddYears(-2));
        await EnsureAsync(await _api.PostAsJsonAsync("/athletes", command));
        List<AthleteSummary> athletes = (await _api.GetFromJsonAsync<List<AthleteSummary>>("/athletes"))!;
        string slug = athletes.First(a => a.Name == $"{firstName} {lastName}").Slug!;
        _athleteSlugs.Add(slug);
        await EnsureAsync(await _api.PutAsJsonAsync($"/athletes/{slug}/kennitala", new SetAthleteKennitalaCommand(KennitalaFor(born))));
        return slug;
    }
}
