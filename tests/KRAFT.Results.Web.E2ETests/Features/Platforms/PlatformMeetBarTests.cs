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

// The operator screen of a meet held today with two platforms, each with one weighed-in lifter.
public sealed class PlatformMeetBarTests(PlaywrightFixture fixture) : IAsyncLifetime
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
        _meetSlug = await TodayMeetWithTwoPlatformsAsync();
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
    public async Task SpaceGAndO_SendNothing_WhileABarLinkHasFocus()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page, 1);
        await page.Locator("nav.meet-bar").GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Pallur 2", Exact = true }).FocusAsync();

        // Act
        await page.Keyboard.PressAsync("Space");
        await page.Keyboard.PressAsync("g");
        await page.Keyboard.PressAsync("o");
        await page.WaitForTimeoutAsync(1500);

        // Assert
        await Expect(page.Locator(".op-start")).ToContainTextAsync("Stöng tilbúin");
        PlatformState state = await ReadPlatformAsync(1);
        state.Clock.ShouldBeNull();
        state.Table.SelectMany(r => r.Attempts).ShouldAllBe(a => a.Good == null);
    }

    [Fact]
    public async Task Space_ActsOnPlatform2_AfterChoosingPallur2InTheBar()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await fixture.LoginAsync(page);
        await OpenPlatformAsync(page, 1);
        ILocator link = page.Locator("nav.meet-bar").GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Pallur 2", Exact = true });
        await link.FocusAsync();

        // Act
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator(".op-header .op-muted")).ToHaveTextAsync("Pallur 2, holl 2", new LocatorAssertionsToHaveTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator(".op-start")).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await page.Keyboard.PressAsync("Space");

        // Assert
        await Expect(page.Locator(".op-start")).ToContainTextAsync("Lyfta hafin", new LocatorAssertionsToContainTextOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator("nav.meet-bar a[aria-current='page']")).ToHaveTextAsync("Pallur 2");
        (await ReadPlatformAsync(2)).Clock.ShouldNotBeNull();
        (await ReadPlatformAsync(1)).Clock.ShouldBeNull();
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

    private async Task OpenPlatformAsync(IPage page, int number)
    {
        await InteractivePage.OpenInteractiveAsync(page, $"{fixture.BaseUrl}/meets/{_meetSlug}/platforms/{number}");
        await Expect(page.Locator(".op-start")).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = PageConstants.DefaultTimeoutMs });
        await Expect(page.Locator("nav.meet-bar").GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Pallur 2", Exact = true }))
            .ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });
    }

    private async Task<PlatformState> ReadPlatformAsync(int number) =>
        (await _api.GetFromJsonAsync<PlatformState>($"/meets/{_meetSlug}/platforms/{number}"))!;

    // Registers two lifters while registration is open, closes it, draws lots and proposes groups, puts the second lifter
    // in a group of a second platform, then moves the meet to today and weighs both in.
    private async Task<string> TodayMeetWithTwoPlatformsAsync()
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

        List<(string Slug, decimal Limit)> lifters = [];

        for (int i = 0; i < 2; i++)
        {
            string slug = await CreateLifterAsync(clubId);
            NominationCandidateCheck check = (await _api.GetFromJsonAsync<NominationCandidateCheck>($"/meets/{meet}/nominations/check?athlete={slug}"))!;
            NominationWeightCategoryOption weightCategory = check.Options.Single(o => o.Slug == "open").WeightCategories[0];
            await EnsureAsync(await _api.PostAsJsonAsync($"/meets/{meet}/nominations", new CreateNominationCommand(slug, "open", weightCategory.WeightCategoryId)));
            lifters.Add((slug, decimal.Parse(weightCategory.Title, CultureInfo.InvariantCulture)));
        }

        await MoveMeetAsync(meet, startsInDays: 10);
        await EnsureAsync(await _api.PostAsync(new Uri($"/meets/{meet}/preparation/lots", UriKind.Relative), null));
        await EnsureAsync(await _api.PostAsync(new Uri($"/meets/{meet}/preparation/groups/proposal", UriKind.Relative), null));
        await EnsureAsync(await _api.PostAsync(new Uri($"/meets/{meet}/preparation/platforms", UriKind.Relative), null));
        MeetPreparation preparation = (await _api.GetFromJsonAsync<MeetPreparation>($"/meets/{meet}/preparation"))!;
        int secondPlatformId = preparation.Platforms.Single(p => p.Number == 2).PlatformId;
        HttpResponseMessage added = await _api.PostAsJsonAsync($"/meets/{meet}/preparation/groups", new AddGroupCommand(secondPlatformId));
        await EnsureAsync(added);
        int groupId = await added.Content.ReadFromJsonAsync<int>();
        await EnsureAsync(await _api.PutAsJsonAsync($"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifters[1].Slug], groupId)));

        await MoveMeetAsync(meet, startsInDays: 0);

        foreach ((string slug, decimal limit) in lifters)
        {
            WeighInCommand weighIn = new(limit - 1m, [new Opener(Discipline.Squat, 100m), new Opener(Discipline.Bench, 70m), new Opener(Discipline.Deadlift, 120m)]);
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
