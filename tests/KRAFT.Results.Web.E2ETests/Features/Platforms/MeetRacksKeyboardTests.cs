using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;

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
        _meetSlug ??= await TodayMeetAsync();
        await fixture.LoginAsync(page);
        await page.GotoAsync($"{fixture.BaseUrl}/meets/{_meetSlug}/racks");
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
        (await _api.GetFromJsonAsync<MeetRacks>($"/meets/{_meetSlug}/preparation/racks"))!.Groups.Single(g => g.Number == 1).Lifters[row].Settings;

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

    // Registers three lifters while registration is open, closes it, draws lots, puts lots 1 and 2 in group 1 and lot 3
    // in group 2, then moves the meet to today.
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

        for (int i = 0; i < 3; i++)
        {
            string slug = await CreateLifterAsync(clubId);
            NominationCandidateCheck check = (await _api.GetFromJsonAsync<NominationCandidateCheck>($"/meets/{meet}/nominations/check?athlete={slug}"))!;
            NominationWeightCategoryOption weightCategory = check.Options.Single(o => o.Slug == "open").WeightCategories[0];
            await EnsureAsync(await _api.PostAsJsonAsync($"/meets/{meet}/nominations", new CreateNominationCommand(slug, "open", weightCategory.WeightCategoryId)));
        }

        await MoveMeetAsync(meet, startsInDays: 10);
        await EnsureAsync(await _api.PostAsync(new Uri($"/meets/{meet}/preparation/lots", UriKind.Relative), null));
        await EnsureAsync(await _api.PostAsync(new Uri($"/meets/{meet}/preparation/groups/proposal", UriKind.Relative), null));
        await MoveLotThreeToASecondGroupAsync(meet);
        await MoveMeetAsync(meet, startsInDays: 0);
        return meet;
    }

    private async Task MoveLotThreeToASecondGroupAsync(string meet)
    {
        MeetPreparation proposed = (await _api.GetFromJsonAsync<MeetPreparation>($"/meets/{meet}/preparation"))!;
        await EnsureAsync(await _api.PostAsJsonAsync($"/meets/{meet}/preparation/groups", new AddGroupCommand(proposed.Platforms[0].PlatformId)));
        MeetPreparation preparation = (await _api.GetFromJsonAsync<MeetPreparation>($"/meets/{meet}/preparation"))!;
        List<PreparationGroup> groups = [.. preparation.Sessions.SelectMany(s => s.Groups)];
        string third = groups.SelectMany(g => g.Lifters).Single(l => l.LotNo == 3).AthleteSlug;
        await EnsureAsync(await _api.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([third], groups.Single(g => g.Number == 2).GroupId)));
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
