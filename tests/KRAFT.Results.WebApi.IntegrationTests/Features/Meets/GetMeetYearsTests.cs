using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

// The counts span the whole database, so these tests run in their own collection (own database)
// where no other test class seeds meets. The base seed holds meets of its own, so each test reads
// only the years it seeds.
[Collection(nameof(GetMeetYearsTestsCollection))]
public sealed class GetMeetYearsTests(CollectionFixture fixture) : IAsyncDisposable
{
    private const string Path = "/meets/years";
    private const string MeetsPath = "/meets";

    private readonly HttpClient _client = fixture.Factory!.CreateClient();
    private readonly HttpClient _authorizedClient = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _meetSlugs = [];

    public async ValueTask DisposeAsync()
    {
        foreach (string slug in _meetSlugs)
        {
            await _authorizedClient.DeleteAsync($"{MeetsPath}/{slug}", CancellationToken.None);
        }

        _client.Dispose();
        _authorizedClient.Dispose();
    }

    [Fact]
    public async Task ReturnsOk_ForAnonymousVisitor()
    {
        // Act
        HttpResponseMessage response = await _client.GetAsync(Path, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CountsMeetsPerYear_AscendingByYear()
    {
        // Arrange
        await CreateMeetAsync(new DateOnly(1985, 6, 1));
        await CreateMeetAsync(new DateOnly(1971, 3, 1));
        await CreateMeetAsync(new DateOnly(1985, 1, 20));
        await CreateMeetAsync(new DateOnly(1985, 12, 31));

        // Act
        MeetYears result = await GetYearsAsync();

        // Assert
        result.Years.Where(y => y.Year is 1971 or 1985)
            .ShouldBe([new MeetYearCount(1971, 1), new MeetYearCount(1985, 3)]);
    }

    [Fact]
    public async Task ListsYearsAscending_WithoutEmptyYears()
    {
        // Arrange
        await CreateMeetAsync(new DateOnly(1993, 1, 1));
        await CreateMeetAsync(new DateOnly(1991, 1, 1));

        // Act
        MeetYears result = await GetYearsAsync();

        // Assert
        result.Years.Select(y => y.Year).ShouldBeInOrder(SortDirection.Ascending);
        result.Years.ShouldAllBe(y => y.MeetCount > 0);
        result.Years.ShouldNotContain(y => y.Year == 1992);
    }

    [Fact]
    public async Task CountsMeetsRegardlessOfPublishing()
    {
        // Arrange
        await CreateMeetAsync(new DateOnly(1990, 5, 1), publishedResults: false, publishedInCalendar: false);
        await CreateMeetAsync(new DateOnly(1990, 6, 1));

        // Act
        MeetYears result = await GetYearsAsync();

        // Assert
        result.Years.Where(y => y.Year == 1990).ShouldBe([new MeetYearCount(1990, 2)]);
    }

    [Fact]
    public async Task MultiDayMeet_CountsInTheYearItStarts()
    {
        // Arrange
        await CreateMeetAsync(new DateOnly(1999, 12, 30), endDate: new DateOnly(2000, 1, 2));

        // Act
        MeetYears result = await GetYearsAsync();

        // Assert
        result.Years.Where(y => y.Year is 1999 or 2000).ShouldBe([new MeetYearCount(1999, 1)]);
    }

    [Fact]
    public async Task CountMatchesTheYearList()
    {
        // Arrange
        await CreateMeetAsync(new DateOnly(2003, 2, 1), publishedResults: false);
        await CreateMeetAsync(new DateOnly(2003, 9, 1));

        // Act
        MeetYears result = await GetYearsAsync();

        // Assert
        IReadOnlyList<MeetSummary>? yearList = await _client.GetFromJsonAsync<IReadOnlyList<MeetSummary>>(
            $"{MeetsPath}?year=2003", CancellationToken.None);
        result.Years.Single(y => y.Year == 2003).MeetCount.ShouldBe(yearList.ShouldNotBeNull().Count);
    }

    [Fact]
    public async Task ReturnsTodayAsTheServerUtcDate()
    {
        // Arrange
        DateOnly before = DateOnly.FromDateTime(DateTime.UtcNow);

        // Act
        MeetYears result = await GetYearsAsync();

        // Assert
        DateOnly after = DateOnly.FromDateTime(DateTime.UtcNow);
        result.Today.ShouldBeInRange(before, after);
    }

    private async Task<MeetYears> GetYearsAsync()
    {
        MeetYears? result = await _client.GetFromJsonAsync<MeetYears>(Path, CancellationToken.None);
        return result.ShouldNotBeNull();
    }

    private async Task CreateMeetAsync(
        DateOnly startDate,
        DateOnly? endDate = null,
        bool publishedInCalendar = true,
        bool publishedResults = true)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithEndDate(endDate)
            .WithMeetTypeId(1)
            .WithPublishedResults(publishedResults)
            .WithPublishedInCalendar(publishedInCalendar)
            .Build();

        HttpResponseMessage response = await _authorizedClient.PostAsJsonAsync(MeetsPath, command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        _meetSlugs.Add(response.Headers.Location!.ToString().TrimStart('/'));
    }
}
