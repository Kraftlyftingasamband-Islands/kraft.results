using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(MeetsCollection))]
public sealed class GetEarlierMeetsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string Path = "/meets/earlier";

    private static readonly DateOnly OlderDate = new(2024, 3, 9);
    private static readonly DateOnly NewerDate = new(2025, 3, 8);

    // Every meet in the shared database is listed, so each test reads only the titles that carry its own token.
    private readonly string _token = Guid.NewGuid().ToString("N");
    private readonly List<string> _meetSlugs = [];
    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (string slug in _meetSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _nonAdminHttpClient.Dispose();
        _unauthorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task ReturnsOneRowPerTitle_WithTheNewestMeet()
    {
        // Arrange
        string title = $"Bikarmót {_token}";
        await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle(title).WithStartDate(OlderDate).WithIsRaw(false));
        await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle(title).WithStartDate(NewerDate).WithIsRaw(true));

        // Act
        IReadOnlyList<EarlierMeet> rows = await GetOwnRowsAsync();

        // Assert
        EarlierMeet row = rows.ShouldHaveSingleItem();
        row.ShouldSatisfyAllConditions(
            () => row.StartDate.ShouldBe(NewerDate),
            () => row.IsRaw.ShouldBeTrue());
    }

    [Fact]
    public async Task TreatsTitlesThatDifferInCaseAndSpaces_AsTheSameTitle()
    {
        // Arrange
        await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle($"Íslandsmót {_token} í bekkpressu").WithStartDate(OlderDate));
        await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle($"íslandsmót  {_token.ToUpperInvariant()}   Í BEKKPRESSU").WithStartDate(NewerDate));

        // Act
        IReadOnlyList<EarlierMeet> rows = await GetOwnRowsAsync();

        // Assert
        EarlierMeet row = rows.ShouldHaveSingleItem();
        row.Title.ShouldBe($"íslandsmót  {_token.ToUpperInvariant()}   Í BEKKPRESSU");
    }

    [Fact]
    public async Task KeepsTitlesThatDifferInAccents_Apart()
    {
        // Arrange
        await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle($"Íslandsmót {_token}").WithStartDate(OlderDate));
        await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle($"Islandsmot {_token}").WithStartDate(NewerDate));

        // Act
        IReadOnlyList<EarlierMeet> rows = await GetOwnRowsAsync();

        // Assert
        rows.Count.ShouldBe(2);
    }

    [Fact]
    public async Task PicksTheHighestMeetId_WhenTwoMeetsOfATitleStartTheSameDay()
    {
        // Arrange
        await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle($"Jólamót {_token}").WithStartDate(NewerDate).WithIsRaw(false));
        await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle($"Jólamót  {_token}").WithStartDate(NewerDate).WithIsRaw(true));

        // Act
        IReadOnlyList<EarlierMeet> rows = await GetOwnRowsAsync();

        // Assert
        EarlierMeet row = rows.ShouldHaveSingleItem();
        row.ShouldSatisfyAllConditions(
            () => row.Title.ShouldBe($"Jólamót  {_token}"),
            () => row.IsRaw.ShouldBeTrue());
    }

    [Fact]
    public async Task OrdersRowsNewestFirst()
    {
        // Arrange
        await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle($"A {_token}").WithStartDate(OlderDate));
        await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle($"B {_token}").WithStartDate(NewerDate));
        await CreateMeetAsync(new CreateMeetCommandBuilder().WithTitle($"C {_token}").WithStartDate(OlderDate.AddDays(30)));

        // Act
        IReadOnlyList<EarlierMeet> rows = await GetOwnRowsAsync();

        // Assert
        rows.Select(r => r.Title).ShouldBe([$"B {_token}", $"C {_token}", $"A {_token}"]);
    }

    [Fact]
    public async Task ListsAMeetThatIsHiddenUnpublishedAndNotYetHeld()
    {
        // Arrange
        DateOnly nextYear = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1);
        await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithTitle($"Falið mót {_token}")
            .WithStartDate(nextYear)
            .WithPublishedInCalendar(false)
            .WithPublishedResults(false));

        // Act
        IReadOnlyList<EarlierMeet> rows = await GetOwnRowsAsync();

        // Assert
        EarlierMeet row = rows.ShouldHaveSingleItem();
        row.StartDate.ShouldBe(nextYear);
    }

    [Fact]
    public async Task ReturnsEachCopiedValue_OfADomesticMeet()
    {
        // Arrange
        string title = $"Meistaramót {_token}";
        await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithTitle(title)
            .WithStartDate(NewerDate)
            .WithMeetTypeId(2)
            .WithResultModeId(2)
            .WithIsRaw(true)
            .WithIsInternational(false)
            .WithIsChampionship(true)
            .WithCalcPlaces(true)
            .WithRecordsPossible(false)
            .WithIsInTeamCompetition(true)
            .WithShowTeamPoints(false));

        // Act
        IReadOnlyList<EarlierMeet> rows = await GetOwnRowsAsync();

        // Assert
        rows.ShouldHaveSingleItem().ShouldBe(new EarlierMeet(
            title,
            NewerDate,
            MeetTypeId: 2,
            ResultModeId: 2,
            IsRaw: true,
            IsInternational: false,
            IsChampionship: true,
            CalcPlaces: true,
            RecordsPossible: false,
            IsInTeamCompetition: true,
            ShowTeamPoints: false));
    }

    [Fact]
    public async Task ReturnsEachCopiedValue_OfAnInternationalMeet()
    {
        // Arrange
        string title = $"Norðurlandamót {_token}";
        await CreateMeetAsync(new CreateMeetCommandBuilder()
            .WithTitle(title)
            .WithStartDate(NewerDate)
            .WithMeetTypeId(1)
            .WithResultModeId(1)
            .WithIsRaw(false)
            .WithIsInternational(true)
            .WithIsChampionship(false)
            .WithCalcPlaces(false)
            .WithRecordsPossible(true)
            .WithIsInTeamCompetition(false)
            .WithShowTeamPoints(false));

        // Act
        IReadOnlyList<EarlierMeet> rows = await GetOwnRowsAsync();

        // Assert
        rows.ShouldHaveSingleItem().ShouldBe(new EarlierMeet(
            title,
            NewerDate,
            MeetTypeId: 1,
            ResultModeId: 1,
            IsRaw: false,
            IsInternational: true,
            IsChampionship: false,
            CalcPlaces: false,
            RecordsPossible: true,
            IsInTeamCompetition: false,
            ShowTeamPoints: false));
    }

    [Fact]
    public async Task ReturnsForbidden_WhenUserIsNotAdmin()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReturnsUnauthorized_WhenSignedOut()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task CreateMeetAsync(CreateMeetCommandBuilder builder)
    {
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/meets", builder.Build(), CancellationToken.None);
        response.EnsureSuccessStatusCode();
        _meetSlugs.Add(response.Headers.Location!.ToString().TrimStart('/'));
    }

    private async Task<IReadOnlyList<EarlierMeet>> GetOwnRowsAsync()
    {
        IReadOnlyList<EarlierMeet>? rows = await _authorizedHttpClient.GetFromJsonAsync<IReadOnlyList<EarlierMeet>>(Path, CancellationToken.None);

        return rows.ShouldNotBeNull()
            .Where(r => r.Title.Contains(_token, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}
