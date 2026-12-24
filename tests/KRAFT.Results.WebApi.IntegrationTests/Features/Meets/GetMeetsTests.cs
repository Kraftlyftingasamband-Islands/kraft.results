using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(MeetsCollection))]
public sealed class GetMeetsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/meets";

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();
    private string _meetSlug = string.Empty;
    private string _meetTitle = string.Empty;
    private string _disciplineMeetSlug = string.Empty;

    public async ValueTask InitializeAsync()
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2099, 1, 1))
            .Build();

        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();

        _meetSlug = createResponse.Headers.Location!.ToString().TrimStart('/');
        _meetTitle = command.Title;
    }

    public async ValueTask DisposeAsync()
    {
        if (!string.IsNullOrEmpty(_disciplineMeetSlug))
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{_disciplineMeetSlug}", CancellationToken.None);
        }

        if (!string.IsNullOrEmpty(_meetSlug))
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{_meetSlug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _unauthorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task ReturnsOk()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deserializes()
    {
        // Arrange

        // Act
        IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>(Path, CancellationToken.None);

        // Assert
        response.ShouldNotBeNull();
    }

    [Fact]
    public async Task ReturnsMeets()
    {
        // Arrange

        // Act
        IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>(Path, CancellationToken.None);

        // Assert
        response!.ShouldContain(x => x.Title == _meetTitle);
    }

    [Fact]
    public async Task ReturnsCategoryIsClassicIsUpcomingAndParticipantCount()
    {
        // Arrange — meet starting in 2099 is upcoming (strict > today)
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2099, 2, 1))
            .WithMeetTypeId(1)
            .WithIsRaw(true)
            .Build();

        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();
        _disciplineMeetSlug = createResponse.Headers.Location!.ToString().TrimStart('/');

        // Act
        IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>(Path, CancellationToken.None);

        // Assert
        IReadOnlyList<MeetSummary> meets = response.ShouldNotBeNull();
        meets.ShouldContain(x => x.Slug == _disciplineMeetSlug);
        MeetSummary meet = meets.First(x => x.Slug == _disciplineMeetSlug);
        meet.ShouldSatisfyAllConditions(
            () => meet.Category.ShouldBe(KRAFT.Results.Contracts.Constants.Powerlifting),
            () => meet.IsClassic.ShouldBeTrue(),
            () => meet.IsUpcoming.ShouldBeTrue(),
            () => meet.ParticipantCount.ShouldBe(0));
    }

    [Fact]
    public async Task WhenMeetStartedInThePast_IsUpcomingIsFalse()
    {
        // Arrange — use the default meet created in InitializeAsync (2099-01-01) but also
        // create one in the past to assert IsUpcoming=false
        CreateMeetCommand pastCommand = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2020, 1, 1))
            .WithMeetTypeId(1)
            .WithIsRaw(true)
            .Build();

        HttpResponseMessage pastResponse = await _authorizedHttpClient.PostAsJsonAsync(Path, pastCommand, CancellationToken.None);
        pastResponse.EnsureSuccessStatusCode();
        string pastMeetSlug = pastResponse.Headers.Location!.ToString().TrimStart('/');

        try
        {
            // Act
            IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>(Path, CancellationToken.None);

            // Assert
            IReadOnlyList<MeetSummary> meets = response.ShouldNotBeNull();
            meets.ShouldContain(x => x.Slug == pastMeetSlug);
            MeetSummary meet = meets.First(x => x.Slug == pastMeetSlug);
            meet.IsUpcoming.ShouldBeFalse();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{pastMeetSlug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task WhenMeetRunsToday_IsOngoingOnTheYearList()
    {
        // Arrange
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(today.AddDays(-1))
            .WithEndDate(today)
            .Build();

        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();
        string ongoingSlug = createResponse.Headers.Location!.ToString().TrimStart('/');

        try
        {
            // Act
            IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>(
                $"{Path}?year={today.AddDays(-1).Year}", CancellationToken.None);

            // Assert
            MeetSummary meet = response.ShouldNotBeNull().First(x => x.Slug == ongoingSlug);
            meet.ShouldSatisfyAllConditions(
                () => meet.IsOngoing.ShouldBeTrue(),
                () => meet.IsUpcoming.ShouldBeFalse());
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{ongoingSlug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task OnlyReturnsMeetsWithSpecifiedYear()
    {
        // Arrange
        int year = 2099;
        string path = $"{Path}?year={year}";

        CreateMeetCommand secondCommand = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2025, 1, 1))
            .Build();
        HttpResponseMessage secondCreateResponse = await _authorizedHttpClient.PostAsJsonAsync(Path, secondCommand, CancellationToken.None);
        secondCreateResponse.EnsureSuccessStatusCode();
        string secondMeetSlug = secondCreateResponse.Headers.Location!.ToString().TrimStart('/');

        try
        {
            // Act
            IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>(path, CancellationToken.None);

            // Assert
            response!.ShouldNotBeEmpty();
            response.ShouldAllBe(x => x.StartDate.Year == year);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{secondMeetSlug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task Search_ReturnsMeetWhoseTitleContainsSearchText()
    {
        // Arrange
        string search = _meetTitle.Substring(4, 12);

        // Act
        IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>($"{Path}?search={Uri.EscapeDataString($"  {search}  ")}", CancellationToken.None);

        // Assert
        IReadOnlyList<MeetSummary> meets = response.ShouldNotBeNull();
        meets.ShouldContain(x => x.Slug == _meetSlug);
        meets.ShouldAllBe(x => x.Title.Contains(search));
    }

    [Fact]
    public async Task Search_DoesNotReturnMeetWhoseTitleDoesNotContainSearchText()
    {
        // Arrange
        string search = Guid.NewGuid().ToString();

        // Act
        IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>($"{Path}?search={search}", CancellationToken.None);

        // Assert
        IReadOnlyList<MeetSummary> meets = response.ShouldNotBeNull();
        meets.ShouldNotContain(x => x.Slug == _meetSlug);
    }

    [Fact]
    public async Task SearchAndYear_ReturnsOnlyMeetsMatchingBoth()
    {
        // Arrange
        string sharedTitle = $"Leit {Guid.NewGuid()}";
        CreateMeetCommand matchingCommand = new CreateMeetCommandBuilder()
            .WithTitle(sharedTitle)
            .WithStartDate(new DateOnly(2098, 3, 1))
            .Build();
        CreateMeetCommand otherYearCommand = new CreateMeetCommandBuilder()
            .WithTitle(sharedTitle)
            .WithStartDate(new DateOnly(2097, 3, 1))
            .Build();
        CreateMeetCommand otherTitleCommand = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2098, 3, 1))
            .Build();

        HttpResponseMessage matchingResponse = await _authorizedHttpClient.PostAsJsonAsync(Path, matchingCommand, CancellationToken.None);
        matchingResponse.EnsureSuccessStatusCode();
        string matchingSlug = matchingResponse.Headers.Location!.ToString().TrimStart('/');
        HttpResponseMessage otherYearResponse = await _authorizedHttpClient.PostAsJsonAsync(Path, otherYearCommand, CancellationToken.None);
        otherYearResponse.EnsureSuccessStatusCode();
        string otherYearSlug = otherYearResponse.Headers.Location!.ToString().TrimStart('/');
        HttpResponseMessage otherTitleResponse = await _authorizedHttpClient.PostAsJsonAsync(Path, otherTitleCommand, CancellationToken.None);
        otherTitleResponse.EnsureSuccessStatusCode();
        string otherTitleSlug = otherTitleResponse.Headers.Location!.ToString().TrimStart('/');

        try
        {
            // Act
            IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>($"{Path}?year=2098&search={Uri.EscapeDataString(sharedTitle)}", CancellationToken.None);

            // Assert
            IReadOnlyList<MeetSummary> meets = response.ShouldNotBeNull();
            meets.Select(x => x.Slug).ShouldBe([matchingSlug]);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{matchingSlug}", CancellationToken.None);
            await _authorizedHttpClient.DeleteAsync($"/meets/{otherYearSlug}", CancellationToken.None);
            await _authorizedHttpClient.DeleteAsync($"/meets/{otherTitleSlug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task WhitespaceSearch_ReturnsSameMeetsAsNoSearch()
    {
        // Arrange

        // Act
        IReadOnlyList<MeetSummary>? withoutSearch = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>(Path, CancellationToken.None);
        IReadOnlyList<MeetSummary>? withWhitespaceSearch = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>($"{Path}?search=%20%20", CancellationToken.None);

        // Assert
        withWhitespaceSearch.ShouldNotBeNull().Select(x => x.Slug).ShouldBe(withoutSearch.ShouldNotBeNull().Select(x => x.Slug));
    }

    [Fact]
    public async Task WhenEndDateIsAfterStartDate_ReturnsEndDate()
    {
        // Arrange
        string slug = await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2096, 2, 12))
            .WithEndDate(new DateOnly(2096, 2, 14))
            .Build());

        try
        {
            // Act
            MeetSummary meet = await GetMeetAsync(2096, slug);

            // Assert
            meet.EndDate.ShouldBe(new DateOnly(2096, 2, 14));
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task WhenEndDateIsUnset_EndDateIsNull()
    {
        // Arrange
        string slug = await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2096, 3, 12))
            .WithEndDate(null)
            .Build());

        try
        {
            // Act
            MeetSummary meet = await GetMeetAsync(2096, slug);

            // Assert
            meet.EndDate.ShouldBeNull();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task WhenEndDateEqualsStartDate_EndDateIsNull()
    {
        // Arrange
        string slug = await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2096, 4, 12))
            .WithEndDate(new DateOnly(2096, 4, 12))
            .Build());

        try
        {
            // Act
            MeetSummary meet = await GetMeetAsync(2096, slug);

            // Assert
            meet.EndDate.ShouldBeNull();
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReturnsIsInternational(bool isInternational)
    {
        // Arrange
        string slug = await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2096, 5, 12))
            .WithIsInternational(isInternational)
            .WithShowTeamPoints(!isInternational)
            .Build());

        try
        {
            // Act
            MeetSummary meet = await GetMeetAsync(2096, slug);

            // Assert
            meet.IsInternational.ShouldBe(isInternational);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(1, "Kraftlyftingar")]
    [InlineData(2, "Bekkpressa")]
    [InlineData(3, "Réttstöðulyfta")]
    public async Task ReturnsTypeShortNameWithoutSingleLiftSuffix(int meetTypeId, string expected)
    {
        // Arrange
        string slug = await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2096, 6, 12))
            .WithMeetTypeId(meetTypeId)
            .Build());

        try
        {
            // Act
            MeetSummary meet = await GetMeetAsync(2096, slug);

            // Assert
            meet.TypeShortName.ShouldBe(expected);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task MeetsOnTheSameDate_AreOrderedByMeetId()
    {
        // Arrange
        string sharedTitle = $"Sami dagur {Guid.NewGuid()}";
        DateOnly date = new(2095, 7, 4);
        List<string> slugs = [];

        try
        {
            for (int i = 0; i < 3; i++)
            {
                slugs.Add(await CreateMeetAsync(new CreateMeetCommandBuilder()
                    .WithTitle($"{sharedTitle} {i}")
                    .WithStartDate(date)
                    .Build()));
            }

            List<int> meetIds = [];
            foreach (string slug in slugs)
            {
                MeetDetails? details = await _unauthorizedHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);
                meetIds.Add(details.ShouldNotBeNull().MeetId);
            }

            List<string> expected = slugs.Zip(meetIds).OrderBy(x => x.Second).Select(x => x.First).ToList();

            // Act
            IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>(
                $"{Path}?year=2095", CancellationToken.None);

            // Assert
            response.ShouldNotBeNull().Select(x => x.Slug).Where(slugs.Contains).ShouldBe(expected);
        }
        finally
        {
            foreach (string slug in slugs)
            {
                await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
            }
        }
    }

    [Fact]
    public async Task Search_ReturnsMeetWhosePlaceContainsSearchText()
    {
        // Arrange
        string place = $"Staður {Guid.NewGuid():N}";
        string slug = await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2094, 3, 1))
            .WithLocation(place)
            .Build());

        try
        {
            // Act
            IReadOnlyList<MeetSummary> meets = await SearchAsync(place[3..20]);

            // Assert
            meets.Select(x => x.Slug).ShouldBe([slug]);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task Search_WithoutIcelandicLetters_FindsTitleWithThem()
    {
        // Arrange
        string token = Guid.NewGuid().ToString("N");
        string slug = await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithTitle($"Íslandsmeistaramót {token}")
            .WithStartDate(new DateOnly(2094, 4, 1))
            .Build());

        try
        {
            // Act
            IReadOnlyList<MeetSummary> meets = await SearchAsync($"islandsmeistaramot {token}");

            // Assert
            meets.Select(x => x.Slug).ShouldBe([slug]);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task Search_WithUpperCaseIcelandicLetters_FindsTitleByItsSlug()
    {
        // Arrange
        string token = Guid.NewGuid().ToString("N");
        string slug = await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithTitle($"Gardar {token}")
            .WithStartDate(new DateOnly(2094, 5, 1))
            .Build());

        try
        {
            // Act
            IReadOnlyList<MeetSummary> meets = await SearchAsync($"GARÐAR {token}");

            // Assert
            meets.Select(x => x.Slug).ShouldBe([slug]);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task Search_ThatSlugifiesToNothing_AddsNoSlugMatch()
    {
        // Arrange

        // Act
        IReadOnlyList<MeetSummary> meets = await SearchAsync("?!");

        // Assert
        meets.ShouldNotContain(x => x.Slug == _meetSlug);
    }

    [Fact]
    public async Task Search_ListsNewestFirst_ThenHigherMeetIdFirst()
    {
        // Arrange
        string sharedTitle = $"Röð {Guid.NewGuid()}";
        List<string> slugs = [];

        try
        {
            slugs.Add(await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle($"{sharedTitle} a").WithStartDate(new DateOnly(2093, 1, 1)).Build()));
            slugs.Add(await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle($"{sharedTitle} b").WithStartDate(new DateOnly(2094, 6, 1)).Build()));
            slugs.Add(await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle($"{sharedTitle} c").WithStartDate(new DateOnly(2094, 6, 1)).Build()));

            // Act
            IReadOnlyList<MeetSummary> meets = await SearchAsync(sharedTitle);

            // Assert
            meets.Select(x => x.Slug).ShouldBe([slugs[2], slugs[1], slugs[0]]);
        }
        finally
        {
            foreach (string slug in slugs)
            {
                await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
            }
        }
    }

    [Theory]
    [InlineData("domestic", false)]
    [InlineData("international", true)]
    [InlineData("INTERNATIONAL", true)]
    public async Task Scope_ReturnsOnlyMeetsInThatScope(string scope, bool expectedInternational)
    {
        // Arrange
        (string domesticSlug, string internationalSlug, string search) = await CreateDomesticAndInternationalAsync();

        try
        {
            // Act
            IReadOnlyList<MeetSummary> meets = await SearchAsync(search, scope);

            // Assert
            meets.Select(x => x.Slug).ShouldBe([expectedInternational ? internationalSlug : domesticSlug]);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{domesticSlug}", CancellationToken.None);
            await _authorizedHttpClient.DeleteAsync($"/meets/{internationalSlug}", CancellationToken.None);
        }
    }

    [Theory]
    [InlineData("all")]
    [InlineData("abroad")]
    [InlineData("")]
    public async Task Scope_OtherValue_IsIgnored(string scope)
    {
        // Arrange
        (string domesticSlug, string internationalSlug, string search) = await CreateDomesticAndInternationalAsync();

        try
        {
            // Act
            HttpResponseMessage response = await _unauthorizedHttpClient.GetAsync(
                $"{Path}?search={Uri.EscapeDataString(search)}&scope={Uri.EscapeDataString(scope)}", CancellationToken.None);

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            IReadOnlyList<MeetSummary>? meets = await response.Content.ReadFromJsonAsync<IReadOnlyList<MeetSummary>>(CancellationToken.None);
            meets.ShouldNotBeNull().Select(x => x.Slug).ShouldBe([domesticSlug, internationalSlug], ignoreOrder: true);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{domesticSlug}", CancellationToken.None);
            await _authorizedHttpClient.DeleteAsync($"/meets/{internationalSlug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task ScopeAndYear_ReturnsOnlyMeetsMatchingBoth()
    {
        // Arrange
        (string domesticSlug, string internationalSlug, _) = await CreateDomesticAndInternationalAsync();

        try
        {
            // Act
            IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>(
                $"{Path}?year=2092&scope=international", CancellationToken.None);

            // Assert
            IReadOnlyList<MeetSummary> meets = response.ShouldNotBeNull();
            meets.ShouldContain(x => x.Slug == internationalSlug);
            meets.ShouldNotContain(x => x.Slug == domesticSlug);
            meets.ShouldAllBe(x => x.IsInternational && x.StartDate.Year == 2092);
        }
        finally
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{domesticSlug}", CancellationToken.None);
            await _authorizedHttpClient.DeleteAsync($"/meets/{internationalSlug}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task ReturnsAgeGroupsOfEachMeet()
    {
        // Arrange
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(new DateOnly(2099, 2, 1))
            .WithAgeGroups(MeetAgeGroups.Open)
            .Build();

        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();
        _disciplineMeetSlug = createResponse.Headers.Location!.ToString().TrimStart('/');

        // Act
        IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>(Path, CancellationToken.None);

        // Assert
        IReadOnlyList<MeetSummary> meets = response.ShouldNotBeNull();
        meets.First(x => x.Slug == _disciplineMeetSlug).AgeGroups.ShouldBe(MeetAgeGroups.Open);
    }

    private async Task<(string DomesticSlug, string InternationalSlug, string Search)> CreateDomesticAndInternationalAsync()
    {
        string search = $"Umfang {Guid.NewGuid()}";
        string domesticSlug = await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithTitle($"{search} innanlands")
            .WithStartDate(new DateOnly(2092, 2, 1))
            .WithIsInternational(false)
            .Build());
        string internationalSlug = await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithTitle($"{search} erlendis")
            .WithStartDate(new DateOnly(2092, 3, 1))
            .WithIsInternational(true)
            .WithShowTeamPoints(false)
            .Build());

        return (domesticSlug, internationalSlug, search);
    }

    private async Task<IReadOnlyList<MeetSummary>> SearchAsync(string search, string? scope = null)
    {
        string path = $"{Path}?search={Uri.EscapeDataString(search)}";
        if (scope is not null)
        {
            path += $"&scope={Uri.EscapeDataString(scope)}";
        }

        IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>(path, CancellationToken.None);
        return response.ShouldNotBeNull();
    }

    private async Task<string> CreateMeetAsync(CreateMeetCommand command)
    {
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return response.Headers.Location!.ToString().TrimStart('/');
    }

    private async Task<MeetSummary> GetMeetAsync(int year, string slug)
    {
        IReadOnlyList<MeetSummary>? response = await _unauthorizedHttpClient.GetFromJsonAsync<IReadOnlyList<MeetSummary>>($"{Path}?year={year}", CancellationToken.None);
        return response.ShouldNotBeNull().Single(x => x.Slug == slug);
    }
}
