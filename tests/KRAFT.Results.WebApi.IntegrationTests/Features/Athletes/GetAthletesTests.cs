using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;

[Collection(nameof(AthletesCollection))]
public sealed class GetAthletesTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/athletes";

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();
    private string _slug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName("0")
            .WithLastName("0")
            .Build();
        await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        List<AthleteSummary>? athletes = await _authorizedHttpClient.GetFromJsonAsync<List<AthleteSummary>>(Path, CancellationToken.None);
        AthleteSummary athlete = athletes!.First(a => a.Name == "0 0");
        _slug = athlete.Slug!;
    }

    public async ValueTask DisposeAsync()
    {
        if (!string.IsNullOrEmpty(_slug))
        {
            try
            {
                await _authorizedHttpClient.DeleteAsync($"/athletes/{_slug}", CancellationToken.None);
            }
            catch (HttpRequestException)
            {
                // Best-effort cleanup; do not mask test failures.
            }
        }

        _authorizedHttpClient.Dispose();
        _unauthorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task ReturnsOk_WhenNotAuthenticated()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ReturnsOk()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deserializes()
    {
        // Arrange

        // Act
        IReadOnlyList<AthleteSummary>? response = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<AthleteSummary>>(Path, CancellationToken.None);

        // Assert
        response.ShouldNotBeNull();
    }

    [Fact]
    public async Task ReturnsTestAthlete()
    {
        // Arrange

        // Act
        IReadOnlyList<AthleteSummary>? response = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<AthleteSummary>>(Path, CancellationToken.None);

        // Assert
        response!.ShouldContain(x => x.Slug == _slug);
    }

    [Fact]
    public async Task ReturnsTestAthletesOrderedByFirstName()
    {
        // Arrange

        // Act
        IReadOnlyList<AthleteSummary>? response = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<AthleteSummary>>(Path, CancellationToken.None);

        // Assert
        response![0].Name.ShouldBe("0 0");
    }

    [Fact]
    public async Task SeededAthlete_ReturnsParticipationCount()
    {
        // Arrange

        // Act
        IReadOnlyList<AthleteSummary>? response = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<AthleteSummary>>(Path, CancellationToken.None);

        // Assert
        AthleteSummary? seededAthlete = response!.FirstOrDefault(x => x.Slug == TestSeedConstants.Athlete.Slug);
        seededAthlete.ShouldNotBeNull();
        seededAthlete.ParticipationCount.ShouldBe(3);
    }

    [Fact]
    public async Task SeededAthlete_ReturnsTeam()
    {
        // Arrange

        // Act
        IReadOnlyList<AthleteSummary>? response = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<AthleteSummary>>(Path, CancellationToken.None);

        // Assert
        AthleteSummary? seededAthlete = response!.FirstOrDefault(x => x.Slug == TestSeedConstants.Athlete.Slug);
        seededAthlete.ShouldNotBeNull();
        seededAthlete.Club.ShouldBe(TestSeedConstants.Club.Title);
    }

    [Fact]
    public async Task NewAthlete_ReturnsZeroParticipationCount()
    {
        // Arrange

        // Act
        IReadOnlyList<AthleteSummary>? response = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<AthleteSummary>>(Path, CancellationToken.None);

        // Assert
        AthleteSummary? newAthlete = response!.FirstOrDefault(x => x.Slug == _slug);
        newAthlete.ShouldNotBeNull();
        newAthlete.ParticipationCount.ShouldBe(0);
    }

    [Fact]
    public async Task NewAthlete_ReturnsTheClubItWasCreatedIn()
    {
        // Arrange

        // Act
        IReadOnlyList<AthleteSummary>? response = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<AthleteSummary>>(Path, CancellationToken.None);

        // Assert
        AthleteSummary? newAthlete = response!.FirstOrDefault(x => x.Slug == _slug);
        newAthlete.ShouldNotBeNull();
        newAthlete.Club.ShouldBe(TestSeedConstants.Club.Title);
    }

    [Fact]
    public async Task AthleteWithoutClub_ReturnsNullClub()
    {
        // Arrange — the API always gives an athlete a club; athletes registered before that rule may have none
        await fixture.ExecuteSqlAsync($"DELETE FROM ClubHistory WHERE AthleteId = (SELECT AthleteId FROM Athletes WHERE Slug = {_slug})");

        // Act
        IReadOnlyList<AthleteSummary>? response = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<AthleteSummary>>(Path, CancellationToken.None);

        // Assert
        AthleteSummary? athlete = response!.FirstOrDefault(x => x.Slug == _slug);
        athlete.ShouldNotBeNull();
        athlete.Club.ShouldBeNull();
    }

    [Theory]
    [InlineData("thora thordardottir")]
    [InlineData("Þóra Þórðardóttir")]
    [InlineData("þórðardóttir þóra")]
    [InlineData("  THORA   dottir ")]
    public async Task Search_FindsDoubleSpacedAthlete_ByFoldedWordsInAnyOrder(string search)
    {
        // Arrange
        string slug = await CreateAthleteAsync("Þóra ", "Þórðardóttir");

        try
        {
            // Act
            List<AthleteSummary>? response = await _authorizedHttpClient.GetFromJsonAsync<List<AthleteSummary>>(
                $"{Path}?search={Uri.EscapeDataString(search)}",
                CancellationToken.None);

            // Assert
            AthleteSummary match = response!.Single(x => x.Slug == slug);
            match.Name.ShouldBe("Þóra Þórðardóttir");
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task Search_ExcludesAthlete_WhenAWordDoesNotMatch()
    {
        // Arrange
        string slug = await CreateAthleteAsync("Þóra ", "Þórðardóttir");

        try
        {
            // Act
            List<AthleteSummary>? response = await _authorizedHttpClient.GetFromJsonAsync<List<AthleteSummary>>(
                $"{Path}?search=thora+zzzz",
                CancellationToken.None);

            // Assert
            response!.ShouldNotContain(x => x.Slug == slug);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task Search_ReturnsEveryAthlete_WhenQueryIsWhitespace()
    {
        // Arrange

        // Act
        List<AthleteSummary>? all = await _authorizedHttpClient.GetFromJsonAsync<List<AthleteSummary>>(Path, CancellationToken.None);
        List<AthleteSummary>? blank = await _authorizedHttpClient.GetFromJsonAsync<List<AthleteSummary>>($"{Path}?search=%20%20", CancellationToken.None);

        // Assert
        blank!.Count.ShouldBe(all!.Count);
    }

    [Fact]
    public async Task ReturnsAthletes_SortedWithIcelandicAlphabet()
    {
        // Arrange
        string[] firstNames = ["Zzsorta", "Zzsortb", "Zzsortá", "Zzsortþ", "Zzsortæ", "Zzsortö"];
        List<string> slugs = [];
        foreach (string firstName in firstNames)
        {
            slugs.Add(await CreateAthleteAsync(firstName, "Sorttest" + slugs.Count));
        }

        try
        {
            // Act
            List<AthleteSummary>? response = await _authorizedHttpClient.GetFromJsonAsync<List<AthleteSummary>>(Path, CancellationToken.None);

            // Assert
            List<string> order = response!
                .Where(x => x.Slug != null && slugs.Contains(x.Slug))
                .Select(x => x.Name)
                .ToList();
            order.ShouldBe(["Zzsorta Sorttest0", "Zzsortá Sorttest2", "Zzsortb Sorttest1", "Zzsortþ Sorttest3", "Zzsortæ Sorttest4", "Zzsortö Sorttest5"]);
        }
        finally
        {
            foreach (string slug in slugs)
            {
                await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
            }
        }
    }

    private async Task<string> CreateAthleteAsync(string firstName, string lastName)
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .Build();
        HttpResponseMessage created = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        List<AthleteSummary>? athletes = await _authorizedHttpClient.GetFromJsonAsync<List<AthleteSummary>>(
            $"{Path}?search={Uri.EscapeDataString(lastName)}",
            CancellationToken.None);

        return athletes!.Single().Slug!;
    }
}
