using System.Net.Http.Json;

using KRAFT.Results.Contracts.Platforms;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Platforms;

// The keys of "Statíf" in a meet held today with lots 1 and 2 in group 1 and lot 3 in group 2, none of them weighed in.
public sealed class MeetRacksKeyboardTests(PlaywrightFixture fixture) : IAsyncLifetime
{
    private const string SquatHeight = nameof(RackSetting.SquatRackHeight);
    private const string Position = nameof(RackSetting.SquatRackPosition);
    private const string SquatNote = nameof(RackSetting.SquatNote);
    private const string BenchHeight = nameof(RackSetting.BenchRackHeight);
    private const string Safety = nameof(RackSetting.BenchSafetyHeight);
    private const string Blocks = nameof(RackSetting.BenchBlocksCm);
    private const string LiftOff = nameof(RackSetting.BenchLiftOff);

    private readonly MeetHeldToday _meet = new(fixture);

    public async ValueTask InitializeAsync() => await _meet.LogInAsync();

    public async ValueTask DisposeAsync() => await _meet.DisposeAsync();

    [Fact]
    public async Task EnterAndShiftEnter_GoThroughTheHeightsAndPositionOfTwoLifters()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenRacksAsync(page);
        string[] path = [SquatHeight, Position, BenchHeight, Safety];
        await Field(page, 0, SquatHeight).FocusAsync();

        // Act and assert, one field at a time
        for (int step = 1; step < 8; step++)
        {
            await page.Keyboard.PressAsync("Enter");
            await ExpectFocusedAsync(Field(page, step / 4, path[step % 4]));
        }

        for (int step = 6; step >= 0; step--)
        {
            await page.Keyboard.PressAsync("Shift+Enter");
            await ExpectFocusedAsync(Field(page, step / 4, path[step % 4]));
        }
    }

    [Fact]
    public async Task Enter_InAFieldOutsideThePath_GoesToTheNextFieldOfThePath()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenRacksAsync(page);

        // Act and assert
        await Field(page, 0, SquatNote).FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await ExpectFocusedAsync(Field(page, 0, BenchHeight));

        await Field(page, 0, Blocks).FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await ExpectFocusedAsync(Field(page, 1, SquatHeight));
    }

    [Fact]
    public async Task UpAndDown_KeepTheField_AndChangeTheLifter()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenRacksAsync(page);

        foreach (string field in new[] { Safety, Position, LiftOff })
        {
            await Field(page, 0, field).FocusAsync();

            // Act and assert
            await page.Keyboard.PressAsync("ArrowDown");
            await ExpectFocusedAsync(Field(page, 1, field));
            await page.Keyboard.PressAsync("ArrowDown");
            await ExpectFocusedAsync(Field(page, 1, field));
            await page.Keyboard.PressAsync("ArrowUp");
            await ExpectFocusedAsync(Field(page, 0, field));
        }

        (await SettingsAsync(0)).BenchLiftOff.ShouldBe(RackSettings.None.BenchLiftOff);
    }

    [Fact]
    public async Task ANumberOrAnArrow_ChoosesThePosition_AndEnterGoesOn()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenRacksAsync(page);
        await Field(page, 0, Position).FocusAsync();

        // Act
        await page.Keyboard.PressAsync("3");

        // Assert
        await WaitForSettingsAsync(0, s => s.SquatRackPosition == SquatRackPosition.LeftIn);
        await ExpectFocusedAsync(Field(page, 0, Position));
        await page.Keyboard.PressAsync("ArrowRight");
        await WaitForSettingsAsync(0, s => s.SquatRackPosition == SquatRackPosition.RightIn);
        await page.Keyboard.PressAsync("Enter");
        await ExpectFocusedAsync(Field(page, 0, BenchHeight));
    }

    [Fact]
    public async Task Enter_InTheLastField_SavesIt_AndKeepsTheCursor()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenRacksAsync(page);
        ILocator last = Field(page, 1, Safety);
        await last.FillAsync("4");

        // Act
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await WaitForSettingsAsync(1, s => s.BenchSafetyHeight == 4);
        await Expect(page.Locator("[data-rack-lifter]").Nth(1)).ToContainTextAsync("Vistað", new LocatorAssertionsToContainTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await ExpectFocusedAsync(last);
        await Expect(last).ToHaveValueAsync("4");
    }

    [Fact]
    public async Task SearchingByLotNumber_OpensTheLiftersGroup_WithTheCursorInTheFirstField()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenRacksAsync(page);
        ILocator search = page.Locator("[data-rack-search]");
        await search.FocusAsync();

        // Act: no wait between the text and the key, so the key can come before the list is drawn.
        await page.Keyboard.TypeAsync("3");
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await Expect(page.Locator("h2", new PageLocatorOptions { HasText = "Statíf, holl 2" })).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await ExpectFocusedAsync(Field(page, 0, SquatHeight));
        await Expect(page.Locator("[data-rack-lifter] .rk-lot")).ToHaveTextAsync("3");
        await Expect(search).ToHaveValueAsync(string.Empty);
    }

    private static ILocator Field(IPage page, int row, string setting)
    {
        string control = setting switch
        {
            Position => "[role=radio][tabindex='0']",
            LiftOff => "input:checked",
            _ => "input",
        };
        return page.Locator("[data-rack-lifter]").Nth(row).Locator($"[data-rack-setting='{setting}'] {control}");
    }

    private static Task ExpectFocusedAsync(ILocator field) =>
        Expect(field).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = PageConstants.DefaultTimeoutMs });

    // The keys act once the page's script has loaded, which shows when Enter moves the cursor.
    private async Task OpenRacksAsync(IPage page)
    {
        await _meet.CreateAsync(lifters: 3, beforeTheDay: MoveLotThreeToASecondGroupAsync);
        await fixture.LoginAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{fixture.BaseUrl}/meets/{_meet.Slug}/racks");
        await Expect(page.Locator("[data-rack-lifter]")).ToHaveCountAsync(2, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });

        for (int i = 0; i < 50; i++)
        {
            await Field(page, 0, SquatHeight).FocusAsync();
            await page.Keyboard.PressAsync("Enter");

            if (await Field(page, 0, Position).EvaluateAsync<bool>("button => button === document.activeElement"))
            {
                return;
            }

            await page.WaitForTimeoutAsync(100);
        }

        throw new TimeoutException("The page's keys did not start.");
    }

    private async Task<RackSettings> SettingsAsync(int row) =>
        (await _meet.Api.GetFromJsonAsync<MeetRacks>($"/meets/{_meet.Slug}/preparation/racks"))!.Groups.Single(g => g.Number == 1).Lifters[row].Settings;

    private async Task WaitForSettingsAsync(int row, Func<RackSettings, bool> saved)
    {
        for (int i = 0; i < 50; i++)
        {
            if (saved(await SettingsAsync(row)))
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("The setting was not saved.");
    }

    // Lots 1 and 2 stay in group 1.
    private async Task MoveLotThreeToASecondGroupAsync()
    {
        MeetPreparation proposed = (await _meet.Api.GetFromJsonAsync<MeetPreparation>($"/meets/{_meet.Slug}/preparation"))!;
        await MeetHeldToday.EnsureAsync(await _meet.Api.PostAsJsonAsync($"/meets/{_meet.Slug}/preparation/groups", new AddGroupCommand(proposed.Platforms[0].PlatformId)));
        MeetPreparation preparation = (await _meet.Api.GetFromJsonAsync<MeetPreparation>($"/meets/{_meet.Slug}/preparation"))!;
        List<PreparationGroup> groups = [.. preparation.Sessions.SelectMany(s => s.Groups)];
        string third = groups.SelectMany(g => g.Lifters).Single(l => l.LotNo == 3).AthleteSlug;
        await MeetHeldToday.EnsureAsync(await _meet.Api.PutAsJsonAsync($"/meets/{_meet.Slug}/preparation/lifters/group", new MoveLiftersCommand([third], groups.Single(g => g.Number == 2).GroupId)));
    }
}
