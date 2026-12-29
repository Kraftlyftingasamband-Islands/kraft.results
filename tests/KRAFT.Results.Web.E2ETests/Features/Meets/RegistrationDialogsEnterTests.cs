using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;

using Microsoft.Playwright;

using Shouldly;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Meets;

// Enter in the class fields and in "Kennitala" of the three registration dialogs. The lifter is a junior without a
// kennitala, offered the junior and the open class; 74 kg is offered only to juniors.
public sealed class RegistrationDialogsEnterTests(PlaywrightFixture fixture) : IAsyncLifetime
{
    private const string Register = "#register-lifter-dialog";
    private const string Change = "#change-nomination-dialog";
    private const string Request = "#request-nomination-dialog";
    private const string JuniorsOnlyClass = "4";
    private const string OpenClass = "1";
    private const string OtherOpenClass = "2";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly DateOnly MeetDate = Today.AddDays(30);
    private static readonly LocatorAssertionsToBeVisibleOptions Visible = new() { Timeout = PageConstants.DefaultTimeoutMs };
    private static readonly LocatorAssertionsToBeHiddenOptions Hidden = new() { Timeout = PageConstants.DefaultTimeoutMs };
    private static readonly LocatorAssertionsToBeFocusedOptions Focused = new() { Timeout = PageConstants.DefaultTimeoutMs };

#pragma warning disable CA5400 // Cert revocation check not needed in E2E tests
    private readonly HttpClient _api = new(new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
    })
    {
        Timeout = TimeSpan.FromSeconds(30),
    };
#pragma warning restore CA5400

    private readonly string _firstName = $"Ent{Letters(8)}";
    private readonly string _lastName = $"Lyftari{Letters(6)}";
    private readonly DateOnly _born = new(MeetDate.Year - 21, 1, 15);
    private string _meetSlug = string.Empty;
    private string _lifterSlug = string.Empty;
    private string? _username;
    private int _clubId;

    private string LifterName => $"{_firstName} {_lastName}";

    private string Kennitala => $"{_born.Day:D2}{_born.Month:D2}{_born.Year % 100:D2}{RandomNumberGenerator.GetInt32(0, 1000).ToString("D3", CultureInfo.InvariantCulture)}0";

    public async ValueTask InitializeAsync()
    {
        _api.BaseAddress = new Uri(fixture.ApiBaseUrl);
        HttpResponseMessage login = await EnsureAsync(_api.PostAsJsonAsync("/users/login", new LoginCommand(TestSeedConstants.User.Username, TestSeedConstants.User.Password)));
        AuthenticatedResponse auth = (await login.Content.ReadFromJsonAsync<AuthenticatedResponse>())!;
        _api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        HttpResponseMessage club = await EnsureAsync(_api.PostAsJsonAsync("/teams", new CreateClubCommand($"Enterfélag {Letters(6)}", Letters(3).ToUpperInvariant(), $"Enterfélag {Letters(8)}", TestSeedConstants.Country.Code)));
        _clubId = int.Parse(club.Headers.Location!.ToString().TrimStart('/'), CultureInfo.InvariantCulture);

        HttpResponseMessage meet = await EnsureAsync(_api.PostAsJsonAsync("/meets", new CreateMeetCommand(
            $"Entermót {Letters(8)}",
            MeetDate,
            MeetTypeId: 1,
            EndDate: MeetDate,
            RegistrationOpensOn: Today.AddDays(-1),
            AgeGroups: MeetAgeGroups.Juniors | MeetAgeGroups.Open)));
        _meetSlug = meet.Headers.Location!.ToString().TrimStart('/');
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            AllMeetNominations nominations = await NominationsAsync();

            foreach (AdminRegisteredLifter lifter in nominations.Registered)
            {
                await EnsureAsync(_api.DeleteAsync(new Uri($"/meets/{_meetSlug}/nominations/{lifter.NominationId}", UriKind.Relative)));
            }

            foreach (NominationRequest request in nominations.Requests)
            {
                await EnsureAsync(_api.PostAsJsonAsync($"/meets/{_meetSlug}/nominations/{request.NominationId}/decline", new DeclineNominationRequestCommand("Próf")));
            }

            await EnsureAsync(_api.DeleteAsync(new Uri($"/meets/{_meetSlug}", UriKind.Relative)));

            // Deleting the user ends their claim, and an athlete with an active claim cannot be deleted.
            if (_username is not null)
            {
                List<UserSummary> users = (await _api.GetFromJsonAsync<List<UserSummary>>("/users"))!;
                UserSummary user = users.Single(u => u.Email == EmailOf(_username));
                await EnsureAsync(_api.DeleteAsync(new Uri($"/users/{user.UserId}", UriKind.Relative)));
            }

            await EnsureAsync(_api.DeleteAsync(new Uri($"/athletes/{_lifterSlug}", UriKind.Relative)));
        }
        finally
        {
            _api.Dispose();
        }
    }

    [Fact]
    public async Task Register_MovesToTheExemption_AndSpaceThenEnterRegisters()
    {
        // Arrange
        await CreateLifterAsync(joinedOn: Today);
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenRegisterDialogAsync(page);
        ILocator exemption = page.Locator($"{Register}-exemption");

        // Act
        await page.Keyboard.PressAsync("ArrowDown");
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await Expect(exemption).ToBeFocusedAsync(Focused);
        await Expect(exemption).Not.ToBeCheckedAsync();
        (await NominationsAsync()).Registered.ShouldBeEmpty();

        // Act
        await page.Keyboard.PressAsync("Space");
        await Expect(page.Locator($"{Register}-register")).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await Expect(page.Locator(".nomination-dialog-saved")).ToBeVisibleAsync(Visible);
        (await NominationsAsync()).Registered.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Register_EnterInTheOpenList_OnlyPicks_AndTheNextEnterRegisters()
    {
        // Arrange
        await CreateLifterAsync(joinedOn: Today.AddYears(-2));
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenRegisterDialogAsync(page);
        ILocator weight = page.Locator($"{Register}-weight");
        await page.Keyboard.PressAsync("ArrowDown");
        string first = await weight.InputValueAsync();
        ApiProxy.HeldRequest sent = HoldRegistration();

        // Act
        await page.Keyboard.PressAsync("Alt+ArrowDown");
        await page.WaitForFunctionAsync("id => document.getElementById(id).matches(':open')", "register-lifter-dialog-weight");

        // Chromium keeps the open list's keys from the page; a browser that passes them on must still get its own Enter.
        bool keepsDefault = await weight.EvaluateAsync<bool>("select => select.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }))");
        await page.Keyboard.PressAsync("ArrowDown");
        await page.Keyboard.PressAsync("Enter");

        // Assert
        keepsDefault.ShouldBeTrue();
        await page.WaitForFunctionAsync("id => !document.getElementById(id).matches(':open')", "register-lifter-dialog-weight");
        string picked = await weight.InputValueAsync();
        picked.ShouldNotBe(first);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        sent.Arrived.IsCompleted.ShouldBeFalse();

        // Act
        await page.Keyboard.PressAsync("Enter");
        await sent.Arrived.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        sent.Release();

        // Assert
        await Expect(page.Locator(".nomination-dialog-saved")).ToBeVisibleAsync(Visible);
        (await NominationsAsync()).Registered.ShouldHaveSingleItem().WeightCategoryId.ToString(CultureInfo.InvariantCulture).ShouldBe(picked);
    }

    [Fact]
    public async Task Register_SendsOnce_WhenEnterIsHeldDown_AndPressedAgainWhileSending()
    {
        // Arrange
        await CreateLifterAsync(joinedOn: Today.AddYears(-2));
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await OpenRegisterDialogAsync(page);
        ApiProxy.HeldRequest first = HoldRegistration();
        await page.Keyboard.PressAsync("ArrowDown");

        // Act
        await page.Keyboard.DownAsync("Enter");
        await page.Keyboard.DownAsync("Enter");
        await first.Arrived.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        ApiProxy.HeldRequest second = HoldRegistration();
        await page.Keyboard.DownAsync("Enter");
        await page.Keyboard.UpAsync("Enter");
        await page.Keyboard.PressAsync("Enter");
        first.Release();

        // Assert
        await Expect(page.Locator(".nomination-dialog-saved")).ToBeVisibleAsync(Visible);
        await Expect(page.Locator($"{Register}-search")).ToBeFocusedAsync(Focused);
        second.Arrived.IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public async Task Change_WaitsForAClass_AfterAnAgeCategoryChangeClearedIt()
    {
        // Arrange
        await CreateLifterAsync(joinedOn: Today.AddYears(-2));
        await EnsureAsync(_api.PostAsJsonAsync($"/meets/{_meetSlug}/nominations", new CreateNominationCommand(_lifterSlug, "junior", int.Parse(JuniorsOnlyClass, CultureInfo.InvariantCulture), HasBoardExemption: false), TestContext.Current.CancellationToken));
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenDialogAsync(page, $"/meets/{_meetSlug}/registrations", ".all-registered-change", Change);
        ILocator age = page.Locator($"{Change}-age");
        ILocator weight = page.Locator($"{Change}-weight");
        ILocator kennitala = page.Locator($"{Change}-kennitala");
        ILocator save = page.Locator($"{Change} button[type=submit]");
        await Expect(weight).ToHaveValueAsync(JuniorsOnlyClass);

        // Act
        await age.FocusAsync();
        await page.EvaluateAsync(
            """
            id => {
                const age = document.getElementById(id);
                age.value = 'open';
                age.dispatchEvent(new Event('change', { bubbles: true }));
                age.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
            }
            """,
            "change-nomination-dialog-age");

        // Assert
        await Expect(weight).ToHaveValueAsync(string.Empty, new LocatorAssertionsToHaveValueOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(weight).ToBeFocusedAsync(Focused);

        // Act
        await kennitala.FocusAsync();
        await page.Keyboard.InsertTextAsync(Kennitala);
        await Expect(save).ToBeDisabledAsync();
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await Expect(weight).ToBeFocusedAsync(Focused);
        AdminRegisteredLifter unchanged = (await NominationsAsync()).Registered.ShouldHaveSingleItem();
        unchanged.AgeCategorySlug.ShouldBe("junior");
        unchanged.Kennitala.ShouldBeNull();

        // Act
        await weight.SelectOptionAsync(OpenClass);
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await Expect(page.Locator(Change)).ToBeHiddenAsync(Hidden);
        AdminRegisteredLifter changed = (await NominationsAsync()).Registered.ShouldHaveSingleItem();
        changed.AgeCategorySlug.ShouldBe("open");
        changed.WeightCategoryId.ToString(CultureInfo.InvariantCulture).ShouldBe(OpenClass);
        changed.Kennitala.ShouldNotBeNull();
    }

    [Fact]
    public async Task Request_MovesToWhatIsMissing_AndEnterSends_AlsoWhenChangingTheRequest()
    {
        // Arrange
        await CreateLifterAsync(joinedOn: Today.AddYears(-2));
        string username = await RegisterUserAsTheLifterAsync();
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page, username, username);
        await OpenDialogAsync(page, $"/meets/{_meetSlug}", ".meet-request-ask", Request);
        ILocator age = page.Locator($"{Request}-age");
        ILocator weight = page.Locator($"{Request}-weight");
        ILocator kennitala = page.Locator($"{Request}-kennitala");

        // Act
        await kennitala.FocusAsync();
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await Expect(weight).ToBeFocusedAsync(Focused);

        // Act
        await weight.SelectOptionAsync(OpenClass);
        await age.FocusAsync();
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await Expect(kennitala).ToBeFocusedAsync(Focused);
        (await NominationsAsync()).Requests.ShouldBeEmpty();

        // Act
        await page.Keyboard.InsertTextAsync(Kennitala);
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await Expect(page.Locator(Request)).ToBeHiddenAsync(Hidden);
        await Expect(page.Locator(".meet-request-change")).ToBeVisibleAsync(Visible);
        NominationRequest request = (await NominationsAsync()).Requests.ShouldHaveSingleItem();

        // Act
        await page.Locator(".meet-request-change").ClickAsync();
        await Expect(page.Locator(Request)).ToBeVisibleAsync(Visible);
        await weight.SelectOptionAsync(OtherOpenClass);
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await Expect(page.Locator(Request)).ToBeHiddenAsync(Hidden);
        NominationRequest changed = (await NominationsAsync()).Requests.ShouldHaveSingleItem();
        changed.NominationId.ShouldBe(request.NominationId);
        changed.WeightCategoryId.ToString(CultureInfo.InvariantCulture).ShouldBe(OtherOpenClass);
    }

    private static string EmailOf(string username) => $"{username}@example.com";

    private static string Letters(int count) =>
        new([.. Enumerable.Range(0, count).Select(_ => (char)('a' + RandomNumberGenerator.GetInt32(0, 26)))]);

    // Fails with the API's answer, so a broken setup says which step and why.
    private static async Task<HttpResponseMessage> EnsureAsync(Task<HttpResponseMessage> sending)
    {
        HttpResponseMessage response = await sending;

        if (!response.IsSuccessStatusCode)
        {
            string body = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.AbsolutePath} answered {(int)response.StatusCode}: {body}");
        }

        return response;
    }

    private async Task<AllMeetNominations> NominationsAsync() =>
        (await _api.GetFromJsonAsync<AllMeetNominations>($"/meets/{_meetSlug}/nominations/all"))!;

    private ApiProxy.HeldRequest HoldRegistration() =>
        fixture.ApiProxy.Hold(path => path == $"/meets/{_meetSlug}/nominations");

    private async Task CreateLifterAsync(DateOnly joinedOn)
    {
        await EnsureAsync(_api.PostAsJsonAsync("/athletes", new CreateAthleteCommand(_firstName, _lastName, TestSeedConstants.Country.Code, _clubId, _born, "m", joinedOn)));
        List<AthleteSummary> athletes = (await _api.GetFromJsonAsync<List<AthleteSummary>>("/athletes"))!;
        _lifterSlug = athletes.First(a => a.Name == LifterName).Slug!;
    }

    private async Task<string> RegisterUserAsTheLifterAsync()
    {
        string username = $"enter{Letters(8)}";
        HttpResponseMessage registered = await EnsureAsync(_api.PostAsJsonAsync("/users/register", new RegisterUserCommand(username, _firstName, _lastName, EmailOf(username), username)));
        _username = username;
        AuthenticatedResponse user = (await registered.Content.ReadFromJsonAsync<AuthenticatedResponse>())!;

        using HttpRequestMessage claiming = new(HttpMethod.Post, $"/athletes/{_lifterSlug}/claims");
        claiming.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        HttpResponseMessage claimed = await EnsureAsync(_api.SendAsync(claiming));
        AthleteClaimState claim = (await claimed.Content.ReadFromJsonAsync<AthleteClaimState>())!;
        await EnsureAsync(_api.PostAsync(new Uri($"/claims/{claim.ClaimId}/approve", UriKind.Relative), null));
        return username;
    }

    private async Task OpenDialogAsync(IPage page, string path, string opener, string dialog)
    {
        await page.GotoAsync($"{fixture.BaseUrl}{path}");
        await Expect(page.Locator(opener)).ToBeVisibleAsync(Visible);
        await page.WaitForFunctionAsync("() => window.Blazor !== undefined", null, new PageWaitForFunctionOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.Locator(opener).ClickAsync();
        await Expect(page.Locator(dialog)).ToBeVisibleAsync(Visible);
    }

    // The lifter has no recent result, so the cursor is in "Þyngdarflokkur" with no class chosen.
    private async Task OpenRegisterDialogAsync(IPage page)
    {
        await fixture.LoginAsync(page);
        await OpenDialogAsync(page, $"/meets/{_meetSlug}/registrations", ".all-registrations-register", Register);
        await page.Locator($"{Register}-search").FocusAsync();
        await page.Keyboard.InsertTextAsync(LifterName);
        await Expect(page.Locator("[role=option][aria-selected=true]")).ToContainTextAsync(LifterName, new LocatorAssertionsToContainTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator($"{Register}-weight")).ToBeFocusedAsync(Focused);
    }
}
