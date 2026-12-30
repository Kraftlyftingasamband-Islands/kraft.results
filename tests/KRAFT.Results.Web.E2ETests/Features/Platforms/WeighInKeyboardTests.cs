using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;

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

// The keys of the weigh-in in a meet held today with two lifters in group 1, neither of them weighed in.
public sealed class WeighInKeyboardTests(PlaywrightFixture fixture) : IAsyncLifetime
{
    private const string BodyWeight = "Líkamsþyngd";
    private const string Squat = "Hnébeygja, opnun";
    private const string Bench = "Bekkpressa, opnun";
    private const string Deadlift = "Réttstöðulyfta, opnun";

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
    private readonly List<Uri> _registrations = [];
    private readonly Dictionary<string, decimal> _classLimits = [];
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

                foreach (MeetParticipation participation in await _api.GetFromJsonAsync<List<MeetParticipation>>($"/meets/{_meetSlug}/participations") ?? [])
                {
                    await EnsureAsync(await _api.DeleteAsync(new Uri($"/meets/{meet.MeetId}/participants/{participation.ParticipationId}", UriKind.Relative)));
                }

                // A meet with registrations is not deleted.
                foreach (Uri registration in _registrations)
                {
                    await EnsureAsync(await _api.PostAsJsonAsync($"{registration}/removal", new RemoveNominationCommand("Prófun lokið")));
                }

                await EnsureAsync(await _api.DeleteAsync(new Uri($"/meets/{_meetSlug}", UriKind.Relative)));
            }

            foreach (string slug in _athleteSlugs)
            {
                await EnsureAsync(await _api.DeleteAsync(new Uri($"/athletes/{slug}", UriKind.Relative)));
            }
        }
        finally
        {
            _api.Dispose();
        }
    }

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
        string outside = (_classLimits[lifters[1].AthleteSlug] + 5m).ToString(CultureInfo.InvariantCulture);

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

        // Ctrl+Enter saves what is in the field in focus.
        await page.Keyboard.TypeAsync(second);
        await page.Keyboard.PressAsync("Control+Enter");
        await Expect(page.Locator("form.wi-form")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await ExpectFocusedAsync(page.Locator(".wi-groups button[aria-pressed='true']"));

        List<WeighInLifter> saved = await LiftersAsync();
        saved[0].BodyWeight.ShouldBe(decimal.Parse(first, CultureInfo.InvariantCulture));
        saved[0].Openers.Select(o => o.Weight).ShouldBe([100m, 70m, 120m], ignoreOrder: true);
        saved[1].BodyWeight.ShouldBe(decimal.Parse(second, CultureInfo.InvariantCulture));
        saved[1].Openers.ShouldHaveSingleItem().Weight.ShouldBe(110m);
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

    private string BodyWeightWithin(WeighInLifter lifter) => (_classLimits[lifter.AthleteSlug] - 1m).ToString(CultureInfo.InvariantCulture);

    private async Task OpenWeighInAsync(IPage page)
    {
        _meetSlug ??= await TodayMeetAsync();
        await fixture.LoginAsync(page);
        await page.GotoAsync($"{fixture.BaseUrl}/meets/{_meetSlug}/weigh-in");
    }

    private async Task<List<WeighInLifter>> LiftersAsync() =>
        [.. (await _api.GetFromJsonAsync<MeetWeighIn>($"/meets/{_meetSlug}/preparation/weigh-in"))!.Groups.Single().Lifters];

    // Registers two lifters while registration is open, closes it, draws lots, proposes the one group, then moves the
    // meet to today.
    private async Task<string> TodayMeetAsync()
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

        // Known to the clean-up from here on, also when a later step fails.
        _meetSlug = meet;

        for (int i = 0; i < 2; i++)
        {
            string slug = await CreateLifterAsync(clubId);
            NominationCandidateCheck check = (await _api.GetFromJsonAsync<NominationCandidateCheck>($"/meets/{meet}/nominations/check?athlete={slug}"))!;
            NominationWeightCategoryOption weightCategory = check.Options.Single(o => o.Slug == "open").WeightCategories[0];
            HttpResponseMessage registration = await _api.PostAsJsonAsync($"/meets/{meet}/nominations", new CreateNominationCommand(slug, "open", weightCategory.WeightCategoryId));
            await EnsureAsync(registration);
            _registrations.Add(registration.Headers.Location!);
            _classLimits[slug] = decimal.Parse(weightCategory.Title, CultureInfo.InvariantCulture);
        }

        await MoveMeetAsync(meet, startsInDays: 10);
        await EnsureAsync(await _api.PostAsync(new Uri($"/meets/{meet}/preparation/lots", UriKind.Relative), null));
        await EnsureAsync(await _api.PostAsync(new Uri($"/meets/{meet}/preparation/groups/proposal", UriKind.Relative), null));
        await MoveMeetAsync(meet, startsInDays: 0);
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
    private async Task<string> CreateLifterAsync(int clubId)
    {
        DateOnly born = new DateOnly(1970, 1, 1).AddDays(RandomNumberGenerator.GetInt32(0, 25 * 365));
        string firstName = $"Pall{Letters(6)}";
        string lastName = $"Lyftari{Letters(6)}";
        CreateAthleteCommand command = new(firstName, lastName, TestSeedConstants.Country.Code, clubId, born, "m", Today.AddYears(-2));
        await EnsureAsync(await _api.PostAsJsonAsync("/athletes", command));
        List<AthleteSummary> athletes = (await _api.GetFromJsonAsync<List<AthleteSummary>>("/athletes"))!;
        string slug = athletes.First(a => a.Name == $"{firstName} {lastName}").Slug!;
        _athleteSlugs.Add(slug);
        await EnsureAsync(await _api.PutAsJsonAsync($"/athletes/{slug}/kennitala", new SetAthleteKennitalaCommand(KennitalaFor(born))));
        return slug;
    }
}
