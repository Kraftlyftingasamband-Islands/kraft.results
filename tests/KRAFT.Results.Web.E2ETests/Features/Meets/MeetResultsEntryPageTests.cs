using System.Text.RegularExpressions;

using KRAFT.Results.Tests.Shared;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Meets;

public class MeetResultsEntryPageTests(PlaywrightFixture fixture)
{
    private const string AthleteName = $"{TestSeedConstants.Athlete.FirstName} {TestSeedConstants.Athlete.LastName}";
    private const string SecondLifterName = $"{TestDataSeeder.SecondLifterFirstName} {TestDataSeeder.SecondLifterLastName}";
    private const string SecondOutsiderName = $"{TestDataSeeder.OutsiderFirstName} {TestDataSeeder.SecondOutsiderLastName}";
    private const int PhoneWidth = 390;
    private static readonly TimeSpan HoldTimeout = TimeSpan.FromMilliseconds(PageConstants.DefaultTimeoutMs);

    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task SavesTypedAttemptAsFailed_WhenMinusIsPressedAfterTheNumberAndTheFieldIsLeftWithEnter()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator field = await OpenFieldAsync(page, AthleteName, "Réttstöðulyfta", 2);
        bool saveConfirmed = false;

        try
        {
            // Act
            await field.ClickAsync();
            await field.PressSequentiallyAsync("272.5");
            await field.PressAsync("-");
            Func<Task> saveAnswered = await ExpectAnswerForAsync(field);
            await field.PressAsync("Enter");

            // Assert
            await Expect(field).ToHaveValueAsync("272,5", new LocatorAssertionsToHaveValueOptions { Timeout = PageConstants.DefaultTimeoutMs });
            await Expect(field).ToHaveClassAsync(new Regex("is-failed"));
            await saveAnswered();
            await InteractivePage.ReloadInteractiveAsync(page);
            await WaitForKeyboardHandlingAsync(page);
            await Expect(field).ToHaveValueAsync("272,5");
            saveConfirmed = true;
            await Expect(field).ToHaveAttributeAsync("data-good", "false");
        }
        finally
        {
            await EmptyFieldAsync(field, saveConfirmed);
        }
    }

    [Fact]
    public async Task MovesToTheNextField_WhenEnterIsPressed_AndBack_WhenShiftEnterIsPressed()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator first = await OpenFieldAsync(page, AthleteName, "Hnébeygja", 1);
        ILocator second = page.GetByLabel($"{AthleteName}, Hnébeygja, 2. tilraun");
        await first.FocusAsync();

        // Act
        await first.PressAsync("Enter");
        await Expect(second).ToBeFocusedAsync();
        await second.PressAsync("Shift+Enter");

        // Assert
        await Expect(first).ToBeFocusedAsync();
    }

    [Fact]
    public async Task SavesTheLastFieldOnThePageAndKeepsFocusInIt_WhenEnterIsPressed()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenFieldAsync(page, SecondLifterName, "Réttstöðulyfta", 3);
        string lastId = await page.Locator(".attempt-input").Last.GetAttributeAsync("id")
            ?? throw new InvalidOperationException("The last field has no id.");
        ILocator field = page.Locator($"#{lastId}");
        await field.FocusAsync();
        bool saveConfirmed = false;

        try
        {
            // Act
            await field.PressSequentiallyAsync("252.5");
            Func<Task> saveAnswered = await ExpectAnswerForAsync(field);
            await field.PressAsync("Enter");

            // Assert
            await Expect(field).ToHaveValueAsync("252,5");
            await Expect(field).ToBeFocusedAsync();
            await saveAnswered();
            await InteractivePage.ReloadInteractiveAsync(page);
            await WaitForKeyboardHandlingAsync(page);
            await Expect(field).ToHaveValueAsync("252,5");
            saveConfirmed = true;
        }
        finally
        {
            await EmptyFieldAsync(field, saveConfirmed);
        }
    }

    [Fact]
    public Task FinishesASaveOnItsWay_WhenTheTabIsClosed() =>
        FinishesASaveOnItsWayAsync(async page =>
        {
            TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            page.Close += (_, _) => closed.TrySetResult();

            // Blazor adds its question to the browser a round trip after the save has started.
            await page.WaitForFunctionAsync(
                "() => !window.dispatchEvent(new Event('beforeunload', { cancelable: true }))",
                null,
                new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });

            // Without this the browser skips the page's unload events and never reports the page as left.
            await page.CloseAsync(new PageCloseOptions { RunBeforeUnload = true });
            await closed.Task.WaitAsync(HoldTimeout, TestContext.Current.CancellationToken);
        });

    [Fact]
    public Task FinishesASaveOnItsWay_WhenAnInAppLinkIsFollowed() =>
        FinishesASaveOnItsWayAsync(async page =>
        {
            await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Breyta móti" }).ClickAsync();
            await page.WaitForURLAsync($"**/meets/{TestDataSeeder.SeededMeetSlug}/edit", new PageWaitForURLOptions { Timeout = PageConstants.DefaultTimeoutMs });
        });

    [Fact]
    public async Task MovesToTheSameFieldOfTheNextLifter_WhenArrowDownIsPressed_AndBack_WhenArrowUpIsPressed()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator upper = await OpenFieldAsync(page, AthleteName, "Bekkpressa", 2);
        ILocator lower = page.GetByLabel($"{SecondLifterName}, Bekkpressa, 2. tilraun");
        await upper.FocusAsync();

        // Act
        await upper.PressAsync("ArrowDown");
        await Expect(lower).ToBeFocusedAsync();
        await lower.PressAsync("ArrowUp");

        // Assert
        await Expect(upper).ToBeFocusedAsync();
    }

    [Fact]
    public async Task TogglesTheLift_WhenMinusIsPressedBeforeTheNumber()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator field = await OpenFieldAsync(page, AthleteName, "Hnébeygja", 1);
        await field.FocusAsync();
        await field.PressAsync("Home");

        // Act
        await field.PressAsync("-");

        // Assert
        await Expect(field).ToHaveValueAsync("200,0");
        await Expect(field).ToHaveClassAsync(new Regex("is-failed"));
        await Expect(field).ToHaveAttributeAsync("data-good", "false");

        // Toggled back, the field is unchanged and leaving it saves nothing.
        await field.PressAsync("-");
        await Expect(field).ToHaveClassAsync(new Regex("is-good"));
    }

    [Fact]
    public async Task MarksTheNumberTypedNextAsFailed_WhenMinusIsPressedOnAnEmptyField()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator field = await OpenFieldAsync(page, SecondLifterName, "Hnébeygja", 1);
        await field.FocusAsync();

        try
        {
            // Act
            await field.PressAsync("-");
            await field.PressSequentiallyAsync("180");

            // Assert
            await Expect(field).ToHaveValueAsync("180");
            await Expect(field).ToHaveClassAsync(new Regex("is-failed"));
            await Expect(field).ToHaveAttributeAsync("data-good", "false");
        }
        finally
        {
            // Emptied, the field is as it was when focused and leaving it saves nothing.
            await field.FillAsync(string.Empty);
        }
    }

    [Fact]
    public async Task StartsTheNextVisitGood_WhenAFieldMarkedFailedWithMinusIsLeftEmpty()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator field = await OpenFieldAsync(page, SecondLifterName, "Hnébeygja", 2);
        await field.FocusAsync();
        await field.PressAsync("-");

        try
        {
            // Act
            await field.BlurAsync();
            await field.FocusAsync();
            await field.PressSequentiallyAsync("180");

            // Assert
            await Expect(field).ToHaveAttributeAsync("data-good", "true");
            await Expect(field).ToHaveClassAsync(new Regex("is-good"));
        }
        finally
        {
            await field.FillAsync(string.Empty);
        }
    }

    [Fact]
    public async Task SavesAndShowsBothDecimals_WhenAWeightWithHundredthsIsTypedAndTheFieldIsLeft()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator field = await OpenFieldAsync(page, SecondLifterName, "Bekkpressa", 2);
        await field.FocusAsync();
        await field.FillAsync("102.25");

        try
        {
            // Act
            await field.BlurAsync();

            // Assert
            await Expect(field).ToHaveValueAsync("102,25");

            // The plate warning is rendered only for a saved weight, so it shows once the save is done.
            await Expect(field).ToHaveAttributeAsync("data-warning", "Ekki margfeldi af 2,5 kg", new LocatorAssertionsToHaveAttributeOptions { Timeout = PageConstants.DefaultTimeoutMs });
            await ReloadUntilSavedAsync(page, field, "102,25");
        }
        finally
        {
            await field.FillAsync(string.Empty);
            await field.BlurAsync();
            await Expect(field).ToHaveClassAsync(new Regex("is-empty"), new LocatorAssertionsToHaveClassOptions { Timeout = PageConstants.DefaultTimeoutMs });
        }
    }

    [Fact]
    public async Task SwitchMarksTheLiftFailedAndGood_AndKeepsFocusInTheFieldInsideAPhoneViewport()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(PhoneWidth, 844);
        ILocator field = await OpenFieldAsync(page, SecondLifterName, "Réttstöðulyfta", 3);
        await field.FocusAsync();
        ILocator failed = page.Locator(".attempt-pop").GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Ógilt", Exact = true });
        ILocator good = page.Locator(".attempt-pop").GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Gilt", Exact = true });

        try
        {
            await field.PressSequentiallyAsync("250");

            // Act
            await failed.ClickAsync();

            // Assert
            await Expect(field).ToHaveClassAsync(new Regex("is-failed"));
            await Expect(field).ToBeFocusedAsync();
            await Expect(failed).ToHaveAttributeAsync("aria-pressed", "true");
            LocatorBoundingBoxResult box = await page.Locator(".attempt-pop").BoundingBoxAsync()
                ?? throw new InvalidOperationException("The switch is not shown.");
            box.X.ShouldBeGreaterThanOrEqualTo(0);
            (box.X + box.Width).ShouldBeLessThanOrEqualTo(PhoneWidth);

            await good.ClickAsync();
            await Expect(field).ToHaveClassAsync(new Regex("is-good"));
            await Expect(field).ToBeFocusedAsync();
        }
        finally
        {
            await field.FillAsync(string.Empty);
        }
    }

    [Fact]
    public async Task ShowsTheWeightWithOneDecimal_WhenTheSavedWeightIsTypedWithoutDecimalsAndTheFieldIsLeft()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator field = await OpenFieldAsync(page, AthleteName, "Bekkpressa", 1);
        await field.FocusAsync();
        await field.FillAsync("130");

        // Act
        await field.BlurAsync();

        // Assert
        await Expect(field).ToHaveValueAsync("130,0");
    }

    [Fact]
    public async Task PicksTheFirstMatchForTheTextInTheBox_WhenTheAnswerToAnOlderSearchArrivesLast()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenPageAsync(page);
        ILocator search = page.Locator("#athlete-input");
        ApiProxy.HeldRequest older = _fixture.ApiProxy.Hold(pathAndQuery =>
            pathAndQuery.StartsWith($"/athletes?search={TestDataSeeder.OutsiderFirstName}&", StringComparison.Ordinal));
        await search.ClickAsync();

        // Filled in one go, so each search is sent once; key by key, a slow render can put back older text.
        await search.FillAsync(TestDataSeeder.OutsiderFirstName);
        await older.Arrived.WaitAsync(HoldTimeout, TestContext.Current.CancellationToken);

        // Act
        await search.FillAsync($"{TestDataSeeder.OutsiderFirstName} {TestDataSeeder.SecondOutsiderLastName[0]}");
        await Expect(page.Locator("#athlete-listbox [role='option']").First).ToHaveTextAsync(new Regex(SecondOutsiderName));
        older.Release();
        await older.Answered.WaitAsync(HoldTimeout, TestContext.Current.CancellationToken);

        // The circuit takes the passed-on answer in a moment; a dropped one leaves no sign to wait for.
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        await search.PressAsync("Enter");

        // Assert
        await Expect(search).ToHaveValueAsync(SecondOutsiderName);
    }

    [Fact]
    public async Task EmptiesTheSearchAndMovesToTheFirstEmptyAttempt_WhenALifterInTheMeetIsPicked()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenPageAsync(page);
        ILocator search = page.Locator("#athlete-input");
        await search.ClickAsync();
        await search.FillAsync(TestSeedConstants.Athlete.FirstName);
        await Expect(page.Locator("#athlete-listbox [role='option']").First).ToContainTextAsync("Í mótinu");

        // Act
        await search.PressAsync("Enter");

        // Assert
        ILocator firstEmpty = page.GetByLabel($"{AthleteName}, Hnébeygja, 2. tilraun");
        await Expect(firstEmpty).ToBeFocusedAsync();
        await Expect(firstEmpty).ToBeInViewportAsync();
        await Expect(search).ToHaveValueAsync(string.Empty);
    }

    [Fact]
    public async Task ReturnsToTheSearch_WhenEnterIsPressedInTheLastFieldOfALifterReachedFromTheSearch()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenPageAsync(page);
        ILocator search = page.Locator("#athlete-input");
        await search.ClickAsync();
        await search.FillAsync(TestSeedConstants.Athlete.FirstName);
        await Expect(page.Locator("#athlete-listbox [role='option']").First).ToContainTextAsync("Í mótinu");
        await search.PressAsync("Enter");
        await Expect(page.GetByLabel($"{AthleteName}, Hnébeygja, 2. tilraun")).ToBeFocusedAsync();
        ILocator last = page.GetByLabel($"{AthleteName}, Réttstöðulyfta, 3. tilraun");
        await last.FocusAsync();

        // Act
        await last.PressAsync("Enter");

        // Assert
        await Expect(search).ToBeFocusedAsync();
    }

    [Fact]
    public async Task MovesToTheNextLifter_WhenEnterIsPressedInTheLastFieldOfALifterNotReachedFromTheSearch()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator last = await OpenFieldAsync(page, AthleteName, "Réttstöðulyfta", 3);
        await last.FocusAsync();

        // Act
        await last.PressAsync("Enter");

        // Assert
        await Expect(page.GetByLabel($"{SecondLifterName}, Hnébeygja, 1. tilraun")).ToBeFocusedAsync();
    }

    [Fact]
    public async Task PutsBackTheValueSavesNothingAndReturnsToTheSearch_WhenEscapeIsPressedAfterAChange()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator field = await OpenFieldAsync(page, AthleteName, "Hnébeygja", 1);
        await field.FocusAsync();
        await field.FillAsync("210");
        await field.PressAsync("-");

        // Act
        await field.PressAsync("Escape");

        // Assert
        await Expect(page.Locator("#athlete-input")).ToBeFocusedAsync();
        await Expect(field).ToHaveValueAsync("200,0");
        await Expect(field).ToHaveAttributeAsync("data-good", "true");
        await InteractivePage.ReloadInteractiveAsync(page);
        await WaitForKeyboardHandlingAsync(page);
        await Expect(field).ToHaveValueAsync("200,0");
    }

    [Fact]
    public async Task FoldsTheAddFormOnAPhone_WhenALifterInTheMeetIsPicked_AndOpensItAgain_WhenReturningToTheSearch()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await page.SetViewportSizeAsync(PhoneWidth, 844);
        await OpenPageAsync(page);
        ILocator toggle = page.Locator(".add-toggle");
        ILocator search = page.Locator("#athlete-input");
        await toggle.ClickAsync();
        await Expect(search).ToBeFocusedAsync();
        await search.FillAsync(TestSeedConstants.Athlete.FirstName);
        await Expect(page.Locator("#athlete-listbox [role='option']").First).ToContainTextAsync("Í mótinu");

        // Act
        await search.PressAsync("Enter");
        ILocator firstEmpty = page.GetByLabel($"{AthleteName}, Hnébeygja, 2. tilraun");
        await Expect(firstEmpty).ToBeFocusedAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(search).ToBeHiddenAsync();
        await firstEmpty.PressAsync("Escape");

        // Assert
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(search).ToBeFocusedAsync();
    }

    [Fact]
    public async Task SavesTheTypedPlaceAndMovesToTheFirstAttempt_WhenEnterIsPressed_AndBack_WhenShiftEnterIsPressed()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator place = await OpenPlaceAsync(page, AthleteName);
        ILocator firstAttempt = page.GetByLabel($"{AthleteName}, Hnébeygja, 1. tilraun");
        bool saveConfirmed = false;

        try
        {
            // Act
            await place.FocusAsync();
            await place.PressSequentiallyAsync("07");
            Func<Task> saveAnswered = await ExpectAnswerForAsync(place);
            await place.PressAsync("Enter");

            // Assert
            await Expect(firstAttempt).ToBeFocusedAsync();
            await Expect(place).ToHaveValueAsync("7");
            await saveAnswered();
            await firstAttempt.PressAsync("Shift+Enter");
            await Expect(place).ToBeFocusedAsync();
            await InteractivePage.ReloadInteractiveAsync(page);
            await WaitForKeyboardHandlingAsync(page);
            await Expect(place).ToHaveValueAsync("7");
            saveConfirmed = true;
        }
        finally
        {
            await EmptyFieldAsync(place, saveConfirmed);
        }
    }

    [Fact]
    public async Task MovesToTheNextLiftersPlace_WhenEnterIsPressedInTheLastAttempt()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenPlaceAsync(page, AthleteName);
        ILocator last = page.GetByLabel($"{AthleteName}, Réttstöðulyfta, 3. tilraun");
        await last.FocusAsync();

        // Act
        await last.PressAsync("Enter");

        // Assert
        await Expect(page.GetByLabel($"{SecondLifterName}, sæti")).ToBeFocusedAsync();
    }

    [Fact]
    public async Task ReachesThePlaceBeforeTheAttempts_WhenTabIsPressed()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator place = await OpenPlaceAsync(page, AthleteName);
        await place.FocusAsync();

        // Act: the lifter's name is a link between the two fields.
        await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.PressAsync("Tab");

        // Assert
        await Expect(page.GetByLabel($"{AthleteName}, Hnébeygja, 1. tilraun")).ToBeFocusedAsync();
    }

    [Fact]
    public async Task MovesToThePlaceOfTheNextLifter_WhenArrowDownIsPressed_AndBack_WhenArrowUpIsPressed()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator upper = await OpenPlaceAsync(page, AthleteName);
        ILocator lower = page.GetByLabel($"{SecondLifterName}, sæti");
        await upper.FocusAsync();

        // Act
        await upper.PressAsync("ArrowDown");
        await Expect(lower).ToBeFocusedAsync();
        await lower.PressAsync("ArrowUp");

        // Assert
        await Expect(upper).ToBeFocusedAsync();
    }

    [Fact]
    public async Task PutsBackThePlaceAndReturnsToTheSearch_WhenEscapeIsPressedAfterAChange()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator place = await OpenPlaceAsync(page, AthleteName);
        await place.FocusAsync();
        await place.PressSequentiallyAsync("12");

        // Act
        await place.PressAsync("Escape");

        // Assert
        await Expect(page.Locator("#athlete-input")).ToBeFocusedAsync();
        await Expect(place).ToHaveValueAsync(string.Empty);
        await Expect(place).ToHaveClassAsync(new Regex("is-empty"));
        await Expect(page.Locator(".entry-save-status")).ToContainTextAsync("Allt vistað");
    }

    [Fact]
    public async Task TypesMinusWithoutMarkingThePlaceFailed_AndShowsNoSwitch_WhenMinusIsPressed()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator place = await OpenPlaceAsync(page, SecondLifterName);
        await place.FocusAsync();
        await place.PressSequentiallyAsync("5");

        try
        {
            // Act
            await place.PressAsync("-");

            // Assert
            await Expect(place).ToHaveValueAsync("5-");
            await Expect(place).Not.ToHaveClassAsync(new Regex("is-failed|is-good"));
            await Expect(place).Not.ToHaveAttributeAsync("data-good", new Regex(".*"));
            await Expect(page.Locator(".attempt-switch")).ToBeHiddenAsync();

            await place.BlurAsync();
            await Expect(page.GetByText("Ekki gilt sæti")).ToBeVisibleAsync();
        }
        finally
        {
            await EmptyFieldAsync(place, saveConfirmed: false);
        }
    }

    [Fact]
    public async Task MovesToTheEmptyPlace_WhenALifterInAMeetWithTypedPlacesIsPicked()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator place = await OpenPlaceAsync(page, SecondLifterName);
        ILocator search = page.Locator("#athlete-input");
        await search.ClickAsync();
        await search.FillAsync(TestDataSeeder.SecondLifterFirstName);
        await Expect(page.Locator("#athlete-listbox [role='option']").First).ToContainTextAsync("Í mótinu");

        // Act
        await search.PressAsync("Enter");

        // Assert
        await Expect(place).ToBeFocusedAsync();

        // Enter in the unchanged empty place moves on and sends nothing.
        await place.PressAsync("Enter");
        await Expect(page.GetByLabel($"{SecondLifterName}, Hnébeygja, 1. tilraun")).ToBeFocusedAsync();
        await Expect(page.Locator(".entry-save-status")).ToContainTextAsync("Allt vistað");
    }

    [Fact]
    public async Task KeepsThePlaceBeingTyped_WhenTheRowReloadsAfterAnAttemptIsSaved()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        ILocator place = await OpenPlaceAsync(page, SecondLifterName);
        ILocator attempt = page.GetByLabel($"{SecondLifterName}, Hnébeygja, 1. tilraun");
        ApiProxy.HeldRequest save = await HoldRequestForAsync(attempt);
        await attempt.FocusAsync();
        await attempt.PressSequentiallyAsync("101");
        await attempt.PressAsync("Shift+Enter");
        await save.Arrived.WaitAsync(HoldTimeout, TestContext.Current.CancellationToken);
        await place.PressSequentiallyAsync("12");

        try
        {
            // Act
            save.Release();

            // The plate warning is rendered only for a saved weight, so it shows once the row has reloaded.
            await Expect(attempt).ToHaveAttributeAsync("data-warning", "Ekki margfeldi af 2,5 kg", new LocatorAssertionsToHaveAttributeOptions { Timeout = PageConstants.DefaultTimeoutMs });

            // Assert
            await Expect(place).ToHaveValueAsync("12");
            await Expect(place).ToBeFocusedAsync();
        }
        finally
        {
            save.Release();
            await place.FillAsync(string.Empty);
            await EmptyFieldAsync(attempt, saveConfirmed: true);
        }
    }

    // The keyboard handling is set up once the table has rendered and the circuit is live.
    private static Task<IJSHandle> WaitForKeyboardHandlingAsync(IPage page) =>
        page.WaitForFunctionAsync(
            "() => document.querySelector('.entry-results')?._attemptEntry === true",
            null,
            new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });

    // Call only once the save is known to have been sent: a value not yet sent is lost with the page.
    private static async Task ReloadUntilSavedAsync(IPage page, ILocator field, string expected)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(PageConstants.DefaultTimeoutMs);
        while (true)
        {
            await InteractivePage.ReloadInteractiveAsync(page);
            await Expect(field).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
            await WaitForKeyboardHandlingAsync(page);
            if (await field.InputValueAsync() == expected || DateTime.UtcNow >= deadline)
            {
                break;
            }

            await Task.Delay(250);
        }

        await Expect(field).ToHaveValueAsync(expected);
    }

    // Call before the action that saves or empties the field, then await the result: it completes when the API has
    // answered, whatever the answer. The request is not held back.
    private async Task<Func<Task>> ExpectAnswerForAsync(ILocator field)
    {
        ApiProxy.HeldRequest request = await HoldRequestForAsync(field);
        request.Release();

        return () => request.Answered.WaitAsync(HoldTimeout, TestContext.Current.CancellationToken);
    }

    // Holds the field's next save or delete until the test releases it.
    private async Task<ApiProxy.HeldRequest> HoldRequestForAsync(ILocator field)
    {
        string id = await field.GetAttributeAsync("id")
            ?? throw new InvalidOperationException("The field has no id.");

        // attempt-{participationId}-{discipline}-{round} or place-{participationId}
        string[] parts = id.Split('-');
        string path = parts[0] == "place"
            ? $"/participants/{parts[1]}/place"
            : $"/participants/{parts[1]}/attempts/{parts[2]}/{parts[3]}";
        return _fixture.ApiProxy.Hold(pathAndQuery => pathAndQuery.EndsWith(path, StringComparison.Ordinal));
    }

    // Leaves the page while the save is held on its way to the API, and finds the value when the page is opened again.
    private async Task FinishesASaveOnItsWayAsync(Func<IPage, Task> leaveAsync)
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        IPage reopened = await context.NewPageAsync();
        await _fixture.LoginAsync(reopened);
        ILocator field = await OpenFieldAsync(page, SecondLifterName, "Bekkpressa", 3);
        TaskCompletionSource<string> asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Dialog += async (_, dialog) =>
        {
            asked.TrySetResult(dialog.Type);
            await dialog.AcceptAsync();
        };
        ApiProxy.HeldRequest save = await HoldRequestForAsync(field);

        try
        {
            await field.FocusAsync();
            await field.PressSequentiallyAsync("107.5");
            await field.PressAsync("Enter");
            await save.Arrived.WaitAsync(HoldTimeout, TestContext.Current.CancellationToken);

            // Act
            await leaveAsync(page);
            await asked.Task.WaitAsync(HoldTimeout, TestContext.Current.CancellationToken);

            // The web host ends the circuit a moment after the browser has left, and nothing the test sees tells when.
            await Task.Delay(1000, TestContext.Current.CancellationToken);
            save.Release();
            await save.Answered.WaitAsync(HoldTimeout, TestContext.Current.CancellationToken);

            // Assert
            ILocator reopenedField = await GoToFieldAsync(reopened, SecondLifterName, "Bekkpressa", 3);
            await Expect(reopenedField).ToHaveValueAsync("107,5");
        }
        finally
        {
            save.Release();
            ILocator reopenedField = await GoToFieldAsync(reopened, SecondLifterName, "Bekkpressa", 3);
            bool saved = !string.IsNullOrEmpty(await reopenedField.InputValueAsync());
            await EmptyFieldAsync(reopenedField, saved);
        }
    }

    // An unsaved field sends nothing when emptied, and waiting for it would hide the failure that left it unsaved.
    private async Task EmptyFieldAsync(ILocator field, bool saveConfirmed)
    {
        Func<Task>? deleteAnswered = saveConfirmed ? await ExpectAnswerForAsync(field) : null;
        await field.FillAsync(string.Empty);
        await field.BlurAsync();
        await Expect(field).ToHaveClassAsync(new Regex("is-empty"), new LocatorAssertionsToHaveClassOptions { Timeout = PageConstants.DefaultTimeoutMs });

        if (deleteAnswered is not null)
        {
            await deleteAnswered();
        }
    }

    private async Task OpenPageAsync(IPage page)
    {
        await _fixture.LoginAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetSlug}/results");
        await WaitForKeyboardHandlingAsync(page);
    }

    private async Task<ILocator> OpenPlaceAsync(IPage page, string athlete)
    {
        await _fixture.LoginAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/{TestDataSeeder.TypedPlacesMeetSlug}/results");
        ILocator place = page.GetByLabel($"{athlete}, sæti");
        await Expect(place).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await WaitForKeyboardHandlingAsync(page);

        return place;
    }

    private async Task<ILocator> OpenFieldAsync(IPage page, string athlete, string discipline, int round)
    {
        await _fixture.LoginAsync(page);
        return await GoToFieldAsync(page, athlete, discipline, round);
    }

    private async Task<ILocator> GoToFieldAsync(IPage page, string athlete, string discipline, int round)
    {
        await InteractivePage.OpenInteractiveAsync(page, $"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetSlug}/results");
        ILocator field = page.GetByLabel($"{athlete}, {discipline}, {round}. tilraun");
        await Expect(field).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await WaitForKeyboardHandlingAsync(page);

        return field;
    }
}
