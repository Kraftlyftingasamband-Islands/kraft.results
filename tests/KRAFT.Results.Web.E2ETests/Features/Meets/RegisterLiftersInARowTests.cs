using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;

using Microsoft.Playwright;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Meets;

// A global admin registers lifters one after another in the dialog on "Skráningar", with the keyboard alone.
public sealed class RegisterLiftersInARowTests(PlaywrightFixture fixture) : IAsyncLifetime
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

    private readonly List<(string Slug, string Name)> _lifters = [];
    private string? _meetSlug;

    public async ValueTask InitializeAsync()
    {
        _api.BaseAddress = new Uri(fixture.ApiBaseUrl);
        HttpResponseMessage login = await _api.PostAsJsonAsync("/users/login", new LoginCommand(TestSeedConstants.User.Username, TestSeedConstants.User.Password));
        await EnsureAsync(login);
        AuthenticatedResponse auth = (await login.Content.ReadFromJsonAsync<AuthenticatedResponse>())!;
        _api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        HttpResponseMessage club = await _api.PostAsJsonAsync("/teams", new Contracts.Clubs.CreateClubCommand($"Skráfélag {Letters(6)}", Letters(3).ToUpperInvariant(), $"Skráfélag {Letters(8)}", TestSeedConstants.Country.Code));
        await EnsureAsync(club);
        int clubId = int.Parse(club.Headers.Location!.ToString().TrimStart('/'), CultureInfo.InvariantCulture);

        HttpResponseMessage created = await _api.PostAsJsonAsync("/meets", new CreateMeetCommand(
            $"Skráningarmót {Letters(8)}",
            Today.AddDays(30),
            MeetTypeId: 1,
            EndDate: Today.AddDays(30),
            RegistrationOpensOn: Today.AddDays(-1),
            AgeGroups: MeetAgeGroups.Open));
        await EnsureAsync(created);
        _meetSlug = created.Headers.Location!.ToString().TrimStart('/');

        for (int i = 0; i < 2; i++)
        {
            await CreateLifterAsync(clubId);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_meetSlug is not null)
            {
                // A meet with active registrations cannot be deleted, so the registrations are withdrawn first.
                AllMeetNominations nominations = (await _api.GetFromJsonAsync<AllMeetNominations>($"/meets/{_meetSlug}/nominations/all"))!;

                foreach (AdminRegisteredLifter lifter in nominations.Registered)
                {
                    await EnsureAsync(await _api.DeleteAsync(new Uri($"/meets/{_meetSlug}/nominations/{lifter.NominationId}", UriKind.Relative)));
                }

                await EnsureAsync(await _api.DeleteAsync(new Uri($"/meets/{_meetSlug}", UriKind.Relative)));
            }

            foreach ((string slug, _) in _lifters)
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
    public async Task RegistersTwoLiftersInARow_WithTheKeyboardAlone()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        IPage registrations = await OpenDialogAsync(page);

        // Act
        foreach ((_, string name) in _lifters)
        {
            await RegisterAsync(registrations, name);
            await Expect(registrations.Locator(".nomination-dialog-saved")).ToHaveTextAsync($"Skráning vistuð: {name}", new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
            await Expect(registrations.Locator("#register-lifter-dialog-search")).ToBeFocusedAsync();
            await Expect(registrations.Locator("#register-lifter-dialog-search")).ToHaveValueAsync(string.Empty);
        }

        // Assert
        await Expect(registrations.Locator("#register-lifter-dialog")).ToBeVisibleAsync();
        await Expect(registrations.Locator(".all-registered-lifter")).ToHaveCountAsync(2, new LocatorAssertionsToHaveCountOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    [Fact]
    public async Task Escape_ClosesTheList_AndThenTheDialog()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        IPage registrations = await OpenDialogAsync(page);
        ILocator search = registrations.Locator("#register-lifter-dialog-search");
        await search.PressSequentiallyAsync(_lifters[0].Name[..6]);
        await Expect(search).ToHaveAttributeAsync("aria-expanded", "true", new LocatorAssertionsToHaveAttributeOptions { Timeout = PageConstants.DefaultTimeoutMs });

        // Act
        await registrations.Keyboard.PressAsync("Escape");

        // Assert
        await Expect(search).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(registrations.Locator("[role=option]")).ToHaveCountAsync(0);
        await Expect(registrations.Locator("#register-lifter-dialog")).ToBeVisibleAsync();
        await Expect(search).ToHaveValueAsync(_lifters[0].Name[..6]);

        // Act
        await registrations.Keyboard.PressAsync("Escape");

        // Assert
        await Expect(registrations.Locator("#register-lifter-dialog")).ToBeHiddenAsync();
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

    // The lifter has no recent result, so the cursor goes to the weight class: Arrow down picks the first class,
    // and Tab past "Loka" reaches "Skrá".
    private static async Task RegisterAsync(IPage page, string name)
    {
        ILocator search = page.Locator("#register-lifter-dialog-search");
        await Expect(search).ToBeFocusedAsync();

        // Inserted at once, not typed: the dialog ignores Enter until the answer to the text in the box has arrived,
        // and an answer to part of the name already shows the lifter as highlighted.
        await page.Keyboard.InsertTextAsync(name);
        await Expect(page.Locator("[role=option][aria-selected=true]")).ToContainTextAsync(name, new LocatorAssertionsToContainTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("#register-lifter-dialog-weight")).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.Keyboard.PressAsync("ArrowDown");
        await Expect(page.Locator("#register-lifter-dialog-register")).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.PressAsync("Tab");
        await Expect(page.Locator("#register-lifter-dialog-register")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Enter");
    }

    private async Task<IPage> OpenDialogAsync(IPage page)
    {
        await fixture.LoginAsync(page);
        await page.GotoAsync($"{fixture.BaseUrl}/meets/{_meetSlug}/registrations");
        ILocator open = page.Locator(".all-registrations-register");
        await Expect(open).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.WaitForFunctionAsync("() => window.Blazor !== undefined", null, new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await open.FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("#register-lifter-dialog")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.Locator("#register-lifter-dialog-search").FocusAsync();
        return page;
    }

    // An adult lifter of the club for two years, with a kennitala that matches the date of birth.
    private async Task CreateLifterAsync(int clubId)
    {
        DateOnly born = new DateOnly(1970, 1, 1).AddDays(RandomNumberGenerator.GetInt32(0, 25 * 365));
        string firstName = $"Skr{Letters(8)}";
        string lastName = $"Lyftari{Letters(6)}";
        CreateAthleteCommand command = new(firstName, lastName, TestSeedConstants.Country.Code, clubId, born, "m", Today.AddYears(-2));
        await EnsureAsync(await _api.PostAsJsonAsync("/athletes", command));
        List<AthleteSummary> athletes = (await _api.GetFromJsonAsync<List<AthleteSummary>>("/athletes"))!;
        string slug = athletes.First(a => a.Name == $"{firstName} {lastName}").Slug!;
        _lifters.Add((slug, $"{firstName} {lastName}"));
        await EnsureAsync(await _api.PutAsJsonAsync($"/athletes/{slug}/kennitala", new SetAthleteKennitalaCommand(KennitalaFor(born))));
    }
}
