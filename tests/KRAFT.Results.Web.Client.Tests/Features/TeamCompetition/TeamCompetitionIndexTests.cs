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
    public void YearNavRemainsVisible_WhileLoading()
    {
        // Arrange
        RegisterHttpClient(MakeResponse(), delay: true);

        // Act
        IRenderedComponent<TeamCompetitionIndex> cut = _context.Render<TeamCompetitionIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert — YearNav is outside DataLoader and always renders
        cut.Find(".year-nav").ShouldNotBeNull();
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
        TeamCompetitionMockHandler handler = new(response, delay);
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

    private sealed class TeamCompetitionMockHandler(TeamCompetitionResponse response, bool delay = false) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = JsonContent.Create(response),
            };
        }
    }
}
