using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.Web.Client.Features.TeamCompetition;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.TeamCompetition;

public sealed class TeamCompetitionIndexTests : IDisposable
{
    private const string TeamLogoBaseUrl = "https://example.blob.core.windows.net/images";

    private readonly BunitContext _context = new();
    private readonly List<string> _requestedPaths = [];

    public TeamCompetitionIndexTests()
    {
        _context.JSInterop.SetupVoid("Kraftresults.scrollTimeline", _ => true);
    }

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        RegisterHttpClient(MakeResponse(), delay: true);

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = _context.Render<TeamCompetitionIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki gögn...");
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = _context.Render<TeamCompetitionIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void StripListsEveryMeetInOrder_WithTheLatestSelectableMeetSelected()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        cut.FindAll(".season-strip-bar").Select(b => b.GetAttribute("title")).ShouldBe(["Fyrsta", "Annað", "Óbirt"]);
        cut.Find(".season-strip-bar[aria-current='true']").GetAttribute("title").ShouldBe("Annað");
    }

    [Fact]
    public void StripBarHeight_IsProportionalToPointsGiven()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        cut.FindAll(".season-strip-bar i").Select(i => i.GetAttribute("style"))
            .ShouldBe(["height: max(4px, 50%)", "height: max(4px, 100%)", "height: max(4px, 0%)"]);
    }

    [Fact]
    public void UnselectableMeet_IsDimmedAndDisabled()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        AngleSharp.Dom.IElement unpublished = cut.FindAll(".season-strip-bar")[2];
        unpublished.HasAttribute("disabled").ShouldBeTrue();
        unpublished.ClassList.ShouldContain("is-unavailable");
    }

    [Fact]
    public void SelectingAMeet_ShowsTheStandingsAfterIt()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Act
        cut.FindAll(".season-strip-bar")[0].Click();

        // Assert
        MenRows(cut).Select(r => r.QuerySelector(".race-row-points")!.TextContent).ShouldBe(["15", "13"]);
        MenRows(cut)[0].QuerySelector(".race-row-name")!.TextContent.ShouldContain("Beta");
    }

    [Fact]
    public void PreviousButton_MovesOneSelectableMeetBack()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Act
        cut.Find(".season-strip-step[aria-label='Fyrra mót']").Click();

        // Assert
        cut.Find(".season-strip-bar[aria-current='true']").GetAttribute("title").ShouldBe("Fyrsta");
    }

    [Fact]
    public void NextButton_MovesOneSelectableMeetForward()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();
        cut.FindAll(".season-strip-bar")[0].Click();

        // Act
        cut.Find(".season-strip-step[aria-label='Næsta mót']").Click();

        // Assert
        cut.Find(".season-strip-bar[aria-current='true']").GetAttribute("title").ShouldBe("Annað");
    }

    [Fact]
    public void NextButton_IsDisabled_WhenOnlyUnselectableMeetsFollow()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        cut.Find(".season-strip-step[aria-label='Næsta mót']").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void ShowsRankMoves_SinceThePreviousMeet()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        MenRows(cut)[0].QuerySelector(".race-row-move.is-up")!.TextContent.ShouldContain("▲ 1");
        MenRows(cut)[1].QuerySelector(".race-row-move.is-down")!.TextContent.ShouldContain("▼ 1");
    }

    [Fact]
    public void ShowsNoRankMoves_OnTheFirstMeet()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Act
        cut.FindAll(".season-strip-bar")[0].Click();

        // Assert
        cut.FindAll(".race-row-move").ShouldBeEmpty();
    }

    [Fact]
    public void LeaderPanel_ReadsWinner_WhenSeasonIsFinalAndLastMeetSelected()
    {
        // Arrange
        RegisterHttpClient(SplitSeason() with { IsFinal = true, Meets = SplitSeason().Meets.Take(2).ToList() });

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        cut.FindAll(".race-leader small")[0].TextContent.ShouldBe("Sigurvegari 2025");
    }

    [Fact]
    public void LeaderPanel_ReadsLeaderAfterNOfAllMeets_WhenSeasonIsNotFinal()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        cut.FindAll(".race-leader small")[0].TextContent.ShouldBe("Efst eftir 2 af 3 mótum");
    }

    [Fact]
    public void LeaderPanel_NamesEveryClubSharingFirstPlace()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        cut.FindAll(".race-leader strong")[0].TextContent.ShouldBe("Alpha og Beta");
    }

    [Fact]
    public void ClubBar_HasOneSegmentPerScoringMeet_WithTheSelectedMeetInGold()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        List<AngleSharp.Dom.IElement> segments = MenRows(cut)[0].QuerySelectorAll(".race-row-bar i").ToList();
        segments.Select(i => i.GetAttribute("style")).ShouldBe(["width: 52%", "width: 48%"]);
        segments.Select(i => i.ClassList.Contains("is-selected")).ShouldBe([false, true]);
    }

    [Fact]
    public void ClubBar_HasNoGoldSegment_WhenClubScoredNothingAtTheSelectedMeet()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        MenRows(cut)[1].QuerySelectorAll(".race-row-bar i.is-selected").ShouldBeEmpty();
    }

    [Fact]
    public void OpeningAClubRow_ListsItsMeetsWithCountedResults()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Act
        MenRows(cut)[0].QuerySelector(".race-row-button")!.Click();

        // Assert
        AngleSharp.Dom.IElement detail = MenRows(cut)[0].QuerySelector(".race-row-detail")!;
        detail.QuerySelectorAll("tr").Select(r => string.Join("|", r.QuerySelectorAll("td").Select(td => td.TextContent.Trim()))).ShouldBe(
            ["1. mar.|Annað||12", "1. feb.|Fyrsta|9 + 4|13"]);
        detail.QuerySelector("a[href='/meets/annad-2025']").ShouldNotBeNull();
        detail.QuerySelector(".race-row-season")!.GetAttribute("href").ShouldBe("/teams/alpha/2025");
        MenRows(cut)[0].QuerySelector(".race-row-button")!.GetAttribute("aria-expanded").ShouldBe("true");
    }

    [Fact]
    public void OpeningAnotherClubRow_ClosesTheOpenRowInThatTable()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();
        MenRows(cut)[0].QuerySelector(".race-row-button")!.Click();

        // Act
        MenRows(cut)[1].QuerySelector(".race-row-button")!.Click();

        // Assert
        MenRows(cut).Select(r => r.QuerySelector(".race-row-button")!.GetAttribute("aria-expanded")).ShouldBe(["false", "true"]);
    }

    [Fact]
    public void ShowsWomenAndMenTables_WithAPhoneSwitch_FromGenderSplit()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        cut.FindAll(".race-table-heading").Select(h => h.TextContent).ShouldBe(["Konur", "Karlar"]);
        cut.FindAll(".team-race-gender button").Select(b => b.TextContent).ShouldBe(["Konur", "Karlar"]);
    }

    [Fact]
    public void PhoneSwitch_HidesTheOtherTable()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Act
        cut.FindAll(".team-race-gender button")[1].Click();

        // Assert
        cut.FindAll(".race-table").Select(t => t.ClassList.Contains("is-phone-hidden")).ShouldBe([true, false]);
    }

    [Fact]
    public void ShowsOneCombinedTable_WithoutASwitch_BeforeGenderSplit()
    {
        // Arrange
        RegisterHttpClient(CombinedSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        cut.FindAll(".race-table").Count.ShouldBe(1);
        cut.FindAll(".race-row").Count.ShouldBe(1);
        cut.FindAll(".team-race-gender").ShouldBeEmpty();
    }

    [Fact]
    public void TableWithNoPointsYet_ShowsEmptyStateInsteadOfLeaderPanel()
    {
        // Arrange
        RegisterHttpClient(WomenScoreLate());
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Act
        cut.FindAll(".season-strip-bar")[0].Click();

        // Assert
        AngleSharp.Dom.IElement women = cut.FindAll(".race-table")[0];
        women.QuerySelector(".race-leader").ShouldBeNull();
        women.QuerySelectorAll(".race-row").ShouldBeEmpty();
        women.QuerySelector(".empty-state")!.TextContent.ShouldBe("Engin stig eftir þetta mót.");
    }

    [Fact]
    public void ShowsIcelandicEmptyState_WhenYearHasNoResults()
    {
        // Arrange
        RegisterHttpClient(MakeResponse());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = _context.Render<TeamCompetitionIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".empty-state").TextContent.ShouldBe("Engin stig í liðakeppni 2024."));
    }

    [Fact]
    public void HeadingRemainsVisible_WhileLoading()
    {
        // Arrange
        RegisterHttpClient(MakeResponse(), delay: true);

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = _context.Render<TeamCompetitionIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert
        cut.Find("h1").TextContent.ShouldBe("Liðakeppni 2024");
    }

    [Fact]
    public void HasNoYearArrows()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        cut.FindAll("[aria-label='Fyrra ár'], [aria-label='Næsta ár']").ShouldBeEmpty();
    }

    [Fact]
    public void WinnersRow_HasOneTilePerYear_LinkingToItsSeason()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        AngleSharp.Dom.IElement nav = cut.Find("nav[aria-label='Velja ár']");
        nav.QuerySelector(".winners-title")!.TextContent.ShouldBe("Sigurvegarar");
        nav.QuerySelectorAll(".winners-tile").Select(a => a.GetAttribute("href"))
            .ShouldBe(["/team-competition/2014", "/team-competition/2024", "/team-competition/2025", "/team-competition/2026"]);
    }

    [Fact]
    public void WinnersRow_MarksTheShownYear_AsCurrent()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        cut.Find(".winners-tile[aria-current='page'] .winners-year").TextContent.ShouldBe("2025");
    }

    [Fact]
    public void WinnersTile_ShowsTheWomensWinnerAboveTheMens_FromGenderSplit()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        AngleSharp.Dom.IElement tile = Tile(cut, "2025");
        tile.QuerySelectorAll(".winners-slot").Select(s => s.GetAttribute("title")).ShouldBe(["Alpha", "Beta"]);
        cut.FindAll(".winners-axis span").Select(s => s.TextContent).ShouldBe(["Konur", "Karlar"]);
    }

    [Fact]
    public void WinnersTile_ShowsOneWinner_BeforeGenderSplit()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        Tile(cut, "2014").QuerySelectorAll(".winners-slot").Select(s => s.GetAttribute("title")).ShouldBe(["Gamma"]);
        Tile(cut, "2014").QuerySelector(".winners-slot")!.ClassList.ShouldContain("is-combined");
    }

    [Fact]
    public void WinnersTile_ShowsEveryClubOfASharedWin()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        Tile(cut, "2024").QuerySelectorAll(".winners-slot")[1].GetAttribute("title").ShouldBe("Alpha og Beta");
        Tile(cut, "2024").QuerySelectorAll(".winners-slot")[1].QuerySelectorAll(".team-logo").Length.ShouldBe(2);
    }

    [Fact]
    public void WinnersTile_ShowsTheYearWithoutAWinner_WhenTheSeasonIsNotFinal()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        AngleSharp.Dom.IElement tile = Tile(cut, "2026");
        tile.QuerySelectorAll(".team-logo").ShouldBeEmpty();
        tile.QuerySelector(".winners-year")!.TextContent.ShouldBe("2026");
    }

    [Fact]
    public void WinnersTile_ShowsAShortNameShield_ForAClubWithoutALogo()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        AngleSharp.Dom.IElement logo = Tile(cut, "2025").QuerySelector(".winners-slot .team-logo")!;
        logo.ClassList.ShouldContain("team-logo--shield");
        logo.TextContent.Trim().ShouldBe("ALF");
    }

    [Fact]
    public void WinnersTile_NamesItsWinners_ForScreenReaders()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = RenderLoaded();

        // Assert
        Tile(cut, "2025").QuerySelector(".visually-hidden")!.TextContent.ShouldBe("Konur: Alpha. Karlar: Beta.");
    }

    [Fact]
    public void WinnersRow_ScrollsTheShownYearIntoView()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        RenderLoaded();

        // Assert
        _context.JSInterop.VerifyInvoke("Kraftresults.scrollTimeline");
    }

    [Fact]
    public void WithoutAYear_ShowsTheSeasonTheServerChooses()
    {
        // Arrange
        RegisterHttpClient(SplitSeason());

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = _context.Render<TeamCompetitionIndex>();
        cut.WaitForAssertion(() => cut.FindAll(".race-row").Count.ShouldBeGreaterThan(0));

        // Assert
        _requestedPaths.ShouldContain("/team-competition");
        cut.Find("h1").TextContent.ShouldBe("Liðakeppni 2025");
        cut.Find(".winners-tile[aria-current='page'] .winners-year").TextContent.ShouldBe("2025");
    }

    [Fact]
    public void RendersLogoImg_WhenStandingHasLogoImageFilename()
    {
        // Arrange
        TeamCompetitionStanding standing = new(1, "Þór IF", "Þór", "thor", "thor.png", 100);
        RegisterConfiguration();
        _context.AddAuthorization();

        // Act
        IRenderedComponent<StandingsCard> cut = _context.Render<StandingsCard>(
            parameters => parameters.Add(p => p.Standing, standing));

        // Assert
        AngleSharp.Dom.IElement img = cut.Find(".team-logo img");
        img.GetAttribute("src").ShouldBe($"{TeamLogoBaseUrl}/thor.png?width=64&height=64&crop=auto");
        img.GetAttribute("alt").ShouldBe(string.Empty);
        img.GetAttribute("loading").ShouldBe("lazy");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static TeamCompetitionResponse MakeResponse() =>
        new(
            Year: 2024,
            IsGenderSplit: false,
            Women: [],
            Men: [],
            Combined: [],
            IsFinal: false,
            Meets: [],
            Snapshots: []);

    // Men: after Fyrsta Beta 15, Alpha 13 (9 + 4 counted); after Annað Alpha 13 + 12 = 25, Beta 15 → Alpha up one, Beta down one.
    // Women: Alpha and Beta share first place after Annað.
    private static TeamCompetitionResponse SplitSeason() =>
        new(
            Year: 2025,
            IsGenderSplit: true,
            Women: [new(1, "Alpha", "ALF", "alpha", null, 12), new(1, "Beta", "BET", "beta", null, 12)],
            Men: [new(1, "Alpha", "ALF", "alpha", null, 25), new(2, "Beta", "BET", "beta", null, 15)],
            Combined: [],
            IsFinal: false,
            Meets:
            [
                new("fyrsta-2025", "Fyrsta", new DateOnly(2025, 2, 1), true, 25),
                new("annad-2025", "Annað", new DateOnly(2025, 3, 1), true, 50),
                new("obirt-2025", "Óbirt", new DateOnly(2025, 4, 1), false, 0),
            ],
            Snapshots:
            [
                new(
                    "fyrsta-2025",
                    Women: [new(1, "Alpha", "ALF", "alpha", null, 12, [12])],
                    Men: [new(1, "Beta", "BET", "beta", null, 15, [12, 3]), new(2, "Alpha", "ALF", "alpha", null, 13, [9, 4])],
                    Combined: []),
                new(
                    "annad-2025",
                    Women: [new(1, "Alpha", "ALF", "alpha", null, 12, []), new(1, "Beta", "BET", "beta", null, 12, [12])],
                    Men: [new(1, "Alpha", "ALF", "alpha", null, 25, [12]), new(2, "Beta", "BET", "beta", null, 15, [])],
                    Combined: []),
            ]);

    // Women score first at the second meet, so after the first meet the women's table is empty.
    private static TeamCompetitionResponse WomenScoreLate() =>
        new(
            Year: 2025,
            IsGenderSplit: true,
            Women: [new(1, "Alpha", "ALF", "alpha", null, 12)],
            Men: [new(1, "Beta", "BET", "beta", null, 12)],
            Combined: [],
            IsFinal: false,
            Meets:
            [
                new("fyrsta-2025", "Fyrsta", new DateOnly(2025, 2, 1), true, 12),
                new("annad-2025", "Annað", new DateOnly(2025, 3, 1), true, 12),
            ],
            Snapshots:
            [
                new("fyrsta-2025", Women: [], Men: [new(1, "Beta", "BET", "beta", null, 12, [12])], Combined: []),
                new(
                    "annad-2025",
                    Women: [new(1, "Alpha", "ALF", "alpha", null, 12, [12])],
                    Men: [new(1, "Beta", "BET", "beta", null, 12, [])],
                    Combined: []),
            ]);

    private static TeamCompetitionResponse CombinedSeason() =>
        new(
            Year: 2012,
            IsGenderSplit: false,
            Women: [],
            Men: [],
            Combined: [new(1, "Alpha", "ALF", "alpha", null, 12)],
            IsFinal: true,
            Meets: [new("fyrsta-2012", "Fyrsta", new DateOnly(2012, 2, 1), true, 12)],
            Snapshots: [new("fyrsta-2012", Women: [], Men: [], Combined: [new(1, "Alpha", "ALF", "alpha", null, 12, [12])])]);

    // 2014 combined; 2024 shared men's win; 2025 Alpha women, Beta men; 2026 not final.
    private static TeamCompetitionYears Years() =>
        new(
        [
            new(2014, true, [], [], [new("Gamma", "GAM", "gamma", "gamma.png")]),
            new(2024, true, [new("Alpha", "ALF", "alpha", null)], [new("Alpha", "ALF", "alpha", null), new("Beta", "BET", "beta", null)], []),
            new(2025, true, [new("Alpha", "ALF", "alpha", null)], [new("Beta", "BET", "beta", null)], []),
            new(2026, false, [], [], []),
        ]);

    private static AngleSharp.Dom.IElement Tile(IRenderedComponent<TeamCompetitionIndex> cut, string year) =>
        cut.FindAll(".winners-tile").Single(t => t.QuerySelector(".winners-year")!.TextContent == year);

    private static List<AngleSharp.Dom.IElement> MenRows(IRenderedComponent<TeamCompetitionIndex> cut) =>
        cut.FindAll(".race-table")[1].QuerySelectorAll(".race-row").ToList();

    private IRenderedComponent<TeamCompetitionIndex> RenderLoaded()
    {
        IRenderedComponent<TeamCompetitionIndex> cut = _context.Render<TeamCompetitionIndex>(
            parameters => parameters.Add(p => p.Year, 2025));
        cut.WaitForAssertion(() => cut.FindAll(".race-row").Count.ShouldBeGreaterThan(0));
        return cut;
    }

    private void RegisterConfiguration()
    {
        if (_context.Services.Any(s => s.ServiceType == typeof(IConfiguration)))
        {
            return;
        }

        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ImageBaseUrl"] = TeamLogoBaseUrl,
            })
            .Build();
        _context.Services.AddSingleton(configuration);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(TeamCompetitionResponse response, bool delay = false)
    {
        TeamCompetitionMockHandler handler = new(response, Years(), _requestedPaths, delay);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        RegisterConfiguration();
        _context.AddAuthorization();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        RegisterConfiguration();
        _context.AddAuthorization();
    }

    private sealed class TeamCompetitionMockHandler(
        TeamCompetitionResponse response,
        TeamCompetitionYears years,
        List<string> requestedPaths,
        bool delay) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            string path = request.RequestUri!.AbsolutePath;
            requestedPaths.Add(path);

            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = path == "/team-competition/years" ? JsonContent.Create(years) : JsonContent.Create(response),
            };
        }
    }
}
