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
}
