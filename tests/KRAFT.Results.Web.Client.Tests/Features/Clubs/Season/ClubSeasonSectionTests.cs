using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Web.Client.Features.Clubs.Components.Season;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Clubs.Season;

public sealed class ClubSeasonSectionTests : IDisposable
{
    private const int Year = 2025;

    private readonly BunitContext _context = new();

    public ClubSeasonSectionTests()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://example.com/images" })
            .Build();
        _context.Services.AddSingleton(configuration);
        _context.AddAuthorization();
    }

    [Fact]
    public void Heading_ShowsYear()
    {
        // Act
        IRenderedComponent<ClubSeasonSection> cut = Render(Season([], [], [Meet(1)]));

        // Assert
        cut.Find("h2").TextContent.ShouldBe("Tímabilið 2025");
    }

    [Fact]
    public void ShowsNoResultsMessage_WhenSeasonHasNoMeets()
    {
        // Act
        IRenderedComponent<ClubSeasonSection> cut = Render(Season([], [], []));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".empty-state").TextContent.ShouldBe("Félagið keppti ekki árið 2025."));
        cut.FindAll(".season-top-list").Count.ShouldBe(0);
        cut.FindAll(".season-meet").Count.ShouldBe(0);
    }

    [Fact]
    public void TopLists_ShowWomenThenMenWithNote()
    {
        // Act
        IRenderedComponent<ClubSeasonSection> cut = Render(Season([Lifter("Anna")], [Lifter("Jón")], [Meet(1)]));

        // Assert
        cut.WaitForAssertion(() =>
            cut.FindAll(".season-top-title").Select(h => h.TextContent).ShouldBe(["Stigahæstar", "Stigahæstir"]));
        cut.Find(".season-note").TextContent.ShouldBe("IPF GL-stig fyrir samtölu í klassískum kraftlyftingum");
    }

    [Fact]
    public void TopList_IsLeftOut_ForGenderWithoutQualifyingResult()
    {
        // Act
        IRenderedComponent<ClubSeasonSection> cut = Render(Season([], [Lifter("Jón")], [Meet(1)]));

        // Assert
        cut.WaitForAssertion(() =>
            cut.FindAll(".season-top-title").Select(h => h.TextContent).ShouldBe(["Stigahæstir"]));
    }

    [Fact]
    public void TopRow_ShowsRankPhotoLinkedNameClassTotalAndPoints()
    {
        // Act
        IRenderedComponent<ClubSeasonSection> cut = Render(Season([], [Lifter("Jón"), Lifter("Gunnar")], [Meet(1)]));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".season-top-row").Count.ShouldBe(2));
        IElement row = cut.FindAll(".season-top-row")[1];
        row.QuerySelector(".season-top-rank").ShouldNotBeNull().TextContent.ShouldBe("2");
        row.QuerySelector(".athlete-photo").ShouldNotBeNull();
        IElement link = row.QuerySelector("a.season-top-name").ShouldNotBeNull();
        link.TextContent.ShouldBe("Gunnar");
        link.GetAttribute("href").ShouldBe("/athletes/gunnar");
        row.QuerySelector(".season-top-detail").ShouldNotBeNull().TextContent.ShouldBe("83 kg flokkur, samtala 600,0");
        row.QuerySelector(".season-top-points").ShouldNotBeNull().TextContent.ShouldBe("90,98");
    }

    [Theory]
    [InlineData(1, "1 keppandi")]
    [InlineData(11, "11 keppendur")]
    [InlineData(21, "21 keppandi")]
    [InlineData(18, "18 keppendur")]
    public void MeetRow_ShowsAthleteCount(int count, string expected)
    {
        // Act
        IRenderedComponent<ClubSeasonSection> cut = Render(Season([], [], [Meet(count)]));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".season-meet-count").TextContent.ShouldBe(expected));
    }

    [Fact]
    public void MeetRow_ShowsDateTitleAndNonZeroMedals()
    {
        // Act
        IRenderedComponent<ClubSeasonSection> cut = Render(Season([], [], [Meet(3) with { GoldCount = 2, SilverCount = 0, BronzeCount = 1 }]));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".season-meet-title").TextContent.ShouldBe("Bikarmót"));
        cut.Find(".season-meet-date").TextContent.ShouldContain("14");
        cut.Find(".season-meet-date").TextContent.ShouldContain("nóv.");
        cut.FindAll(".season-medal").Select(m => m.TextContent).ShouldBe(["2 gull", "1 brons"]);
    }

    [Fact]
    public void MeetRow_HasNoMedals_WhenClubWonNone()
    {
        // Act
        IRenderedComponent<ClubSeasonSection> cut = Render(Season([], [], [Meet(1) with { GoldCount = 0 }]));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".season-meet").ShouldNotBeNull());
        cut.FindAll(".season-meet-medals").Count.ShouldBe(0);
    }

    [Fact]
    public void MeetTable_ShowsLifterResultsAndLinkToMeet()
    {
        // Act
        IRenderedComponent<ClubSeasonSection> cut = Render(Season([], [], [Meet(1)]));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".season-meet-table tbody tr").Count.ShouldBe(1));
        IElement row = cut.Find(".season-meet-table tbody tr");
        row.Children.Select(c => c.TextContent).ShouldBe(["1", "Lifter 0", "93", "Opinn flokkur", "500,0", "65,51"]);
        row.QuerySelector("a").ShouldNotBeNull().GetAttribute("href").ShouldBe("/athletes/lifter-0");
        cut.Find(".season-meet-table thead th.col-optional").TextContent.ShouldBe("Aldursflokkur");
        IElement meetLink = cut.Find("a.season-meet-link");
        meetLink.TextContent.ShouldBe("Öll úrslit mótsins");
        meetLink.GetAttribute("href").ShouldBe("/meets/bikarmot");
    }

    [Fact]
    public void MeetTable_ShowsDisqualifiedAsInvalidWithoutPoints()
    {
        // Act
        IRenderedComponent<ClubSeasonSection> cut = Render(Season([], [], [Meet(1) with { Results = [Result(0) with { Rank = -1, Total = 0m, IpfPoints = 0m, Disqualified = true }] }]));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".season-meet-table tbody tr").Count.ShouldBe(1));
        IElement row = cut.Find(".season-meet-table tbody tr");
        row.Children[0].TextContent.ShouldBe("Ógilt");
        row.Children[5].TextContent.ShouldBe("–");
    }

    [Theory]
    [InlineData(true, "Samtala")]
    [InlineData(false, "Árangur")]
    public void MeetTable_HeadsTotalColumnByMeetCategory(bool isPowerlifting, string expected)
    {
        // Act
        IRenderedComponent<ClubSeasonSection> cut = Render(Season([], [], [Meet(1) with { IsPowerlifting = isPowerlifting }]));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".season-meet-table thead th")[4].TextContent.ShouldBe(expected));
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static ClubSeason Season(
        IReadOnlyList<ClubSeasonTopLifter> women,
        IReadOnlyList<ClubSeasonTopLifter> men,
        IReadOnlyList<ClubSeasonMeet> meets) =>
        new(Year, 0, meets.Count, 0, 0, 0, [], women, men, meets);

    private static ClubSeasonTopLifter Lifter(string name) =>
        new(name.ToLowerInvariant(), name, null, "83", 600m, 90.98m);

    private static ClubSeasonMeet Meet(int athleteCount) =>
        new(1, "bikarmot", "Bikarmót", new DateOnly(Year, 11, 14), true, 1, 0, 0, [.. Enumerable.Range(0, athleteCount).Select(Result)]);

    private static ClubSeasonResult Result(int index) =>
        new(index, 1, $"Lifter {index}", $"lifter-{index}", "93", "Opinn flokkur", 500m, 65.51m, false);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private IRenderedComponent<ClubSeasonSection> Render(ClubSeason season)
    {
        HttpClient httpClient = new(new SeasonHandler(season)) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);

        return _context.Render<ClubSeasonSection>(p => p
            .Add(c => c.Slug, "thor")
            .Add(c => c.Year, Year));
    }

    private sealed class SeasonHandler(ClubSeason season) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(season) });
    }
}
