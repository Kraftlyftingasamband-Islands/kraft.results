using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;

namespace KRAFT.Results.Web.E2ETests.Features.Platforms;

// A meet held today with registered lifters in one group, none of them weighed in. It is made through the API's
// endpoints and removed again.
internal sealed class MeetHeldToday(PlaywrightFixture fixture) : IAsyncDisposable
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private readonly List<string> _athleteSlugs = [];
    private readonly List<Uri> _registrations = [];
    private readonly Dictionary<string, decimal> _classLimits = [];

#pragma warning disable CA5400 // Cert revocation check not needed in E2E tests
    internal HttpClient Api { get; } = new(new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
    })
    {
        Timeout = TimeSpan.FromSeconds(30),
    };
#pragma warning restore CA5400

    internal string? Slug { get; private set; }

    // The upper limit of each lifter's registered weight class, by athlete slug.
    internal IReadOnlyDictionary<string, decimal> ClassLimits => _classLimits;

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (Slug is not null)
            {
                MeetDetails meet = (await Api.GetFromJsonAsync<MeetDetails>($"/meets/{Slug}"))!;

                foreach (MeetParticipation participation in await Api.GetFromJsonAsync<List<MeetParticipation>>($"/meets/{Slug}/participations") ?? [])
                {
                    await EnsureAsync(await Api.DeleteAsync(new Uri($"/meets/{meet.MeetId}/participants/{participation.ParticipationId}", UriKind.Relative)));
                }

                // A meet with registrations is not deleted.
                foreach (Uri registration in _registrations)
                {
                    await EnsureAsync(await Api.PostAsJsonAsync($"{registration}/removal", new RemoveNominationCommand("Prófun lokið")));
                }

                await EnsureAsync(await Api.DeleteAsync(new Uri($"/meets/{Slug}", UriKind.Relative)));
            }

            foreach (string slug in _athleteSlugs)
            {
                await EnsureAsync(await Api.DeleteAsync(new Uri($"/athletes/{slug}", UriKind.Relative)));
            }
        }
        finally
        {
            Api.Dispose();
        }
    }

    // Fails with the API's answer, so a broken setup says which step and why.
    internal static async Task EnsureAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            string body = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.AbsolutePath} answered {(int)response.StatusCode}: {body}");
        }
    }

    internal async Task LogInAsync()
    {
        Api.BaseAddress = new Uri(fixture.ApiBaseUrl);
        HttpResponseMessage login = await Api.PostAsJsonAsync("/users/login", new LoginCommand(TestSeedConstants.User.Username, TestSeedConstants.User.Password));
        await EnsureAsync(login);
        AuthenticatedResponse auth = (await login.Content.ReadFromJsonAsync<AuthenticatedResponse>())!;
        Api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
    }

    // Registers the lifters while registration is open, closes it, draws lots, proposes the groups, takes the test's own
    // step, then moves the meet to today.
    internal async Task CreateAsync(int lifters, Func<Task>? beforeTheDay = null, int meetTypeId = 1)
    {
        HttpResponseMessage club = await Api.PostAsJsonAsync("/teams", new Contracts.Clubs.CreateClubCommand($"Pallfélag {Letters(6)}", Letters(3).ToUpperInvariant(), $"Pallfélag {Letters(8)}", TestSeedConstants.Country.Code));
        await EnsureAsync(club);
        int clubId = int.Parse(club.Headers.Location!.ToString().TrimStart('/'), CultureInfo.InvariantCulture);

        HttpResponseMessage created = await Api.PostAsJsonAsync("/meets", new CreateMeetCommand(
            $"Pallmót {Letters(8)}",
            Today.AddDays(30),
            MeetTypeId: meetTypeId,
            EndDate: Today.AddDays(30),
            RegistrationOpensOn: Today.AddDays(-1),
            AgeGroups: MeetAgeGroups.Open));
        await EnsureAsync(created);
        string meet = created.Headers.Location!.ToString().TrimStart('/');

        // Known to the clean-up from here on, also when a later step fails.
        Slug = meet;

        for (int i = 0; i < lifters; i++)
        {
            string slug = await CreateLifterAsync(clubId);
            NominationCandidateCheck check = (await Api.GetFromJsonAsync<NominationCandidateCheck>($"/meets/{meet}/nominations/check?athlete={slug}"))!;
            NominationWeightCategoryOption weightCategory = check.Options.Single(o => o.Slug == "open").WeightCategories[0];
            HttpResponseMessage registration = await Api.PostAsJsonAsync($"/meets/{meet}/nominations", new CreateNominationCommand(slug, "open", weightCategory.WeightCategoryId));
            await EnsureAsync(registration);
            _registrations.Add(registration.Headers.Location!);
            _classLimits[slug] = decimal.Parse(weightCategory.Title, CultureInfo.InvariantCulture);
        }

        await MoveMeetAsync(meet, startsInDays: 10);
        await EnsureAsync(await Api.PostAsync(new Uri($"/meets/{meet}/preparation/lots", UriKind.Relative), null));
        await EnsureAsync(await Api.PostAsync(new Uri($"/meets/{meet}/preparation/groups/proposal", UriKind.Relative), null));

        if (beforeTheDay is not null)
        {
            await beforeTheDay();
        }

        await MoveMeetAsync(meet, startsInDays: 0);
    }

    private static string KennitalaFor(DateOnly dateOfBirth)
    {
        string middle = RandomNumberGenerator.GetInt32(0, 1000).ToString("D3", CultureInfo.InvariantCulture);
        return $"{dateOfBirth.Day:D2}{dateOfBirth.Month:D2}{dateOfBirth.Year % 100:D2}{middle}9";
    }

    private static string Letters(int count) =>
        new([.. Enumerable.Range(0, count).Select(_ => (char)('a' + RandomNumberGenerator.GetInt32(0, 26)))]);

    private async Task MoveMeetAsync(string meet, int startsInDays)
    {
        MeetDetails details = (await Api.GetFromJsonAsync<MeetDetails>($"/meets/{meet}"))!;
        UpdateMeetCommand command = new(
            details.Title,
            Today.AddDays(startsInDays),
            details.MeetTypeId,
            EndDate: Today.AddDays(startsInDays),
            RegistrationOpensOn: Today.AddDays(startsInDays - 30),
            AgeGroups: details.AgeGroups);
        await EnsureAsync(await Api.PutAsJsonAsync($"/meets/{meet}", command));
    }

    // An adult lifter of the club for two years, with a kennitala that matches the date of birth.
    private async Task<string> CreateLifterAsync(int clubId)
    {
        DateOnly born = new DateOnly(1970, 1, 1).AddDays(RandomNumberGenerator.GetInt32(0, 25 * 365));
        string firstName = $"Pall{Letters(6)}";
        string lastName = $"Lyftari{Letters(6)}";
        CreateAthleteCommand command = new(firstName, lastName, TestSeedConstants.Country.Code, clubId, born, "m", Today.AddYears(-2));
        await EnsureAsync(await Api.PostAsJsonAsync("/athletes", command));
        List<AthleteSummary> athletes = (await Api.GetFromJsonAsync<List<AthleteSummary>>("/athletes"))!;
        string slug = athletes.First(a => a.Name == $"{firstName} {lastName}").Slug!;
        _athleteSlugs.Add(slug);
        await EnsureAsync(await Api.PutAsJsonAsync($"/athletes/{slug}/kennitala", new SetAthleteKennitalaCommand(KennitalaFor(born))));
        return slug;
    }
}
