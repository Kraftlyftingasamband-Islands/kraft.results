using System.Globalization;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Platforms;

// The keys of the weigh-in in a meet held today with two lifters in group 1, neither of them weighed in.
public sealed class WeighInKeyboardTests(PlaywrightFixture fixture) : IAsyncLifetime
{
    private const string BodyWeight = "Líkamsþyngd";
    private const string Squat = "Hnébeygja, opnun";
    private const string Bench = "Bekkpressa, opnun";
    private const string Deadlift = "Réttstöðulyfta, opnun";

    private readonly MeetHeldToday _meet = new(fixture);

    public async ValueTask InitializeAsync() => await _meet.LogInAsync();

    public async ValueTask DisposeAsync() => await _meet.DisposeAsync();

    [Fact]
    public async Task TwoLiftersAreWeighedIn_WithTheKeyboardAlone()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenWeighInAsync(page);
        List<WeighInLifter> lifters = await LiftersAsync();
        string first = BodyWeightWithin(lifters[0]);
        string second = BodyWeightWithin(lifters[1]);
        string outside = (_meet.ClassLimits[lifters[1].AthleteSlug] + 5m).ToString(CultureInfo.InvariantCulture);

        // Act and assert: the first lifter, field by field, with a step back.
        await ExpectOpenAsync(page, lifters[0].Name);
        await page.Keyboard.TypeAsync(first);
        await page.Keyboard.PressAsync("Shift+Enter");
        await ExpectFocusedAsync(Field(page, BodyWeight));
        await page.Keyboard.PressAsync("Enter");
        await ExpectFocusedAsync(Field(page, Squat));
        await page.Keyboard.PressAsync("Shift+Enter");
        await ExpectSelectedAsync(Field(page, BodyWeight));
        await page.Keyboard.PressAsync("Enter");
        await page.Keyboard.TypeAsync("100");
        await page.Keyboard.PressAsync("Enter");
        await ExpectFocusedAsync(Field(page, Bench));
        await page.Keyboard.TypeAsync("70");
        await page.Keyboard.PressAsync("Enter");
        await ExpectFocusedAsync(Field(page, Deadlift));
        await page.Keyboard.TypeAsync("120");

        // Enter in the last field saves and opens the next lifter.
        await page.Keyboard.PressAsync("Enter");
        await ExpectOpenAsync(page, lifters[1].Name);

        // A body weight outside the class, saved from body weight, keeps the openers and puts the cursor back.
        await page.Keyboard.PressAsync("Enter");
        await page.Keyboard.TypeAsync("110");
        await page.Keyboard.PressAsync("Shift+Enter");
        await page.Keyboard.TypeAsync(outside);
        await page.Keyboard.PressAsync("Control+Enter");
        await Expect(page.Locator(".wi-field-error")).ToContainTextAsync("kg er utan", new LocatorAssertionsToContainTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await ExpectSelectedAsync(Field(page, BodyWeight));
        await Expect(Field(page, BodyWeight)).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(Field(page, Squat)).ToHaveValueAsync("110");

        // Ctrl+Enter saves what is in the field in focus, and a second one confirms the openers left out.
        await page.Keyboard.TypeAsync(second);
        await page.Keyboard.PressAsync("Control+Enter");
        await ExpectWarningAsync(page, "Bekkpressa: opnun vantar. Réttstöðulyfta: opnun vantar.");
        await page.Keyboard.PressAsync("Control+Enter");
        await Expect(page.Locator("form.wi-form")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await ExpectFocusedAsync(page.Locator(".wi-groups button[aria-pressed='true']"));

        List<WeighInLifter> saved = await LiftersAsync();
        saved[0].BodyWeight.ShouldBe(decimal.Parse(first, CultureInfo.InvariantCulture));
        saved[0].Openers.Select(o => o.Weight).ShouldBe([100m, 70m, 120m], ignoreOrder: true);
        saved[1].BodyWeight.ShouldBe(decimal.Parse(second, CultureInfo.InvariantCulture));
        saved[1].Openers.ShouldHaveSingleItem().Weight.ShouldBe(110m);

        // "Breyta" opens a weighed lifter with the body weight selected, ready to be typed over.
        await page.Locator(".wi-row", new PageLocatorOptions { HasText = lifters[0].Name }).Locator("button").ClickAsync();
        await ExpectOpenAsync(page, lifters[0].Name);
        await Expect(Field(page, BodyWeight)).Not.ToHaveValueAsync(string.Empty);
        await ExpectSelectedAsync(Field(page, BodyWeight));
    }

    [Fact]
    public async Task ASecondEnterSavesTheWarnedWeighIn_AndOpensTheNextLifter()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenWeighInAsync(page);
        List<WeighInLifter> lifters = await LiftersAsync();
        await ExpectOpenAsync(page, lifters[0].Name);
        await TypeWithoutDeadliftAsync(page, lifters[0]);

        // Act and assert: the warning leaves the cursor where it was.
        await page.Keyboard.PressAsync("Enter");
        await ExpectWarningAsync(page, "Réttstöðulyfta: opnun vantar.");
        await ExpectFocusedAsync(Field(page, Deadlift));
        await Expect(page.Locator("form.wi-form button[type='submit']")).ToHaveTextAsync("Skrá vigtun samt");

        await page.Keyboard.PressAsync("Enter");
        await ExpectOpenAsync(page, lifters[1].Name);
        (await LiftersAsync())[0].Openers.Select(o => o.Weight).ShouldBe([100m, 70m]);
    }

    [Fact]
    public async Task AHeldEnterDoesNotConfirmTheWarningItBroughtUp_AndTypingTakesTheWarningAway()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenWeighInAsync(page);
        List<WeighInLifter> lifters = await LiftersAsync();
        await ExpectOpenAsync(page, lifters[0].Name);
        await TypeWithoutDeadliftAsync(page, lifters[0]);
        await page.Keyboard.DownAsync("Enter");
        await ExpectWarningAsync(page, "Réttstöðulyfta: opnun vantar.");

        // Act: a second key down without a key up is a held key.
        await page.Keyboard.DownAsync("Enter");
        await page.Keyboard.UpAsync("Enter");
        await page.Keyboard.TypeAsync("120");

        // Assert: the warning goes without the field being left, and the page has then handled every key before.
        await Expect(page.Locator("form.wi-form .wi-error")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator("form.wi-form button[type='submit']")).ToHaveTextAsync("Skrá vigtun");
        await Expect(Field(page, Deadlift)).ToHaveValueAsync("120");
        await ExpectFocusedAsync(Field(page, Deadlift));
        (await LiftersAsync())[0].ParticipationId.ShouldBeNull();
    }

    [Fact]
    public async Task AHeldEnterActsOnce_AndTabReachesTheButtons()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenWeighInAsync(page);
        string name = (await LiftersAsync())[0].Name;
        await ExpectOpenAsync(page, name);

        // Act and assert: a second key down without a key up is a held key.
        await page.Keyboard.DownAsync("Enter");
        await page.Keyboard.DownAsync("Enter");
        await page.Keyboard.UpAsync("Enter");
        await ExpectFocusedAsync(Field(page, Squat));

        await Field(page, Deadlift).FocusAsync();
        await page.Keyboard.PressAsync("Tab");
        await ExpectFocusedAsync(page.Locator("form.wi-form button[type='submit']"));
        await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("form.wi-form")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await ExpectFocusedAsync(page.Locator(".wi-row", new PageLocatorOptions { HasText = name }).Locator("button"));
    }

    [Fact]
    public async Task EnterPassesFromBodyWeightToTheOnlyMissingOpener_AndSaves_OnceLiftingHasStarted()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await _meet.CreateAsync(lifters: 1);
        WeighInLifter lifter = (await LiftersAsync()).Single();
        decimal bodyWeight = _meet.ClassLimits[lifter.AthleteSlug] - 1m;
        await MeetHeldToday.EnsureAsync(await _meet.Api.PutAsJsonAsync(
            $"/meets/{_meet.Slug}/preparation/weigh-in/{lifter.AthleteSlug}",
            new WeighInCommand(bodyWeight, [new Opener(Discipline.Squat, 100m), new Opener(Discipline.Bench, 70m)], Confirmed: true),
            TestContext.Current.CancellationToken));
        int participationId = (await LiftersAsync()).Single().ParticipationId!.Value;
        await MeetHeldToday.EnsureAsync(await _meet.Api.PostAsJsonAsync($"/meets/{_meet.Slug}/platforms/1/bar-ready", new LiftCommand(participationId, Discipline.Squat, 1), TestContext.Current.CancellationToken));
        await fixture.LoginAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{fixture.BaseUrl}/meets/{_meet.Slug}/weigh-in");

        // Act and assert
        await page.Locator(".wi-row", new PageLocatorOptions { HasText = lifter.Name }).Locator("button").ClickAsync();
        await ExpectOpenAsync(page, lifter.Name);
        await Expect(page.Locator("form.wi-form input")).ToHaveCountAsync(2);
        await page.Keyboard.PressAsync("Enter");
        await ExpectFocusedAsync(Field(page, Deadlift));
        await page.Keyboard.TypeAsync("120");
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("form.wi-form")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });

        (await LiftersAsync()).Single().Openers.ShouldBe([new Opener(Discipline.Squat, 100m), new Opener(Discipline.Bench, 70m), new Opener(Discipline.Deadlift, 120m)]);
    }

    private static Task ExpectWarningAsync(IPage page, string warning) =>
        Expect(page.Locator("form.wi-form .wi-error")).ToHaveTextAsync(warning, new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });

    private static ILocator Field(IPage page, string label) => page.Locator($"form.wi-form input[aria-label='{label}']");

    private static Task ExpectFocusedAsync(ILocator field) =>
        Expect(field).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = PageConstants.DefaultTimeoutMs });

    private static async Task ExpectSelectedAsync(ILocator field)
    {
        await ExpectFocusedAsync(field);
        (await field.EvaluateAsync<bool>("input => input.selectionStart === 0 && input.selectionEnd === input.value.length")).ShouldBeTrue();
    }

    // The form of the lifter is open with the cursor in body weight, which shows that the page's script has loaded.
    private static async Task ExpectOpenAsync(IPage page, string name)
    {
        await Expect(page.Locator("form.wi-form .wi-name")).ToHaveTextAsync(name, new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await ExpectFocusedAsync(Field(page, BodyWeight));
    }

    // Fills the open form from the keyboard down to the deadlift opener, which is left empty with the cursor in it.
    private async Task TypeWithoutDeadliftAsync(IPage page, WeighInLifter lifter)
    {
        foreach (string text in new[] { BodyWeightWithin(lifter), "100", "70" })
        {
            await page.Keyboard.TypeAsync(text);
            await page.Keyboard.PressAsync("Enter");
        }

        await ExpectFocusedAsync(Field(page, Deadlift));
    }

    private string BodyWeightWithin(WeighInLifter lifter) => (_meet.ClassLimits[lifter.AthleteSlug] - 1m).ToString(CultureInfo.InvariantCulture);

    private async Task OpenWeighInAsync(IPage page)
    {
        await _meet.CreateAsync(lifters: 2);
        await fixture.LoginAsync(page);
        await InteractivePage.OpenInteractiveAsync(page, $"{fixture.BaseUrl}/meets/{_meet.Slug}/weigh-in");
    }

    private async Task<List<WeighInLifter>> LiftersAsync() =>
        [.. (await _meet.Api.GetFromJsonAsync<MeetWeighIn>($"/meets/{_meet.Slug}/preparation/weigh-in"))!.Groups.Single().Lifters];
}
