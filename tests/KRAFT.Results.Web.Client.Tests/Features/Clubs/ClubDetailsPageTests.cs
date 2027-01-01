using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Web.Client.Features.Clubs;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Clubs;

public sealed class ClubDetailsPageTests : IDisposable
{
    private const string ClubLogoBaseUrl = "https://example.blob.core.windows.net/images";

    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsLoadingStateInitially()
    {
        // Arrange
        RegisterHttpClient(new ClubDetails("thor", "Þór", "Þór", "Þór IF", "ISL", null, 2025, [], []), delay: true);

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki félag...");
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenTheApiAnswers404()
    {
        // Arrange
        RegisterNotFoundHttpClient();
        RegisterConfiguration();
        _context.AddAuthorization();

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(p => p.Add(c => c.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.Trim().ShouldBe("Félag fannst ekki."));
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenTeamReturnsNull()
    {
        // Arrange
        RegisterNullHttpClient();

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find("[role='alert']").TextContent.ShouldContain("félag");
            cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki");
        });
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void ShowsTeamTitle_WhenLoaded()
    {
        // Arrange
        ClubDetails team = new("thor", "Þór IF", "Þór", "Þór IF", "ISL", null, 2025, [], []);
        RegisterHttpClient(team);

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").TextContent.ShouldContain("Þór IF");
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData(2024)]
    public void SetsBrowserTabTitle_ToTheFullTitle(int? year)
    {
        // Arrange
        RegisterHttpClient(new ClubDetails("thor", "Þór", "ÞÓR", "Íþróttafélagið Þór", "ISL", null, 2025, [], []));

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, year));

        // Assert
        cut.WaitForAssertion(() =>
        {
            RenderFragment title = cut.FindComponent<PageTitle>().Instance.ChildContent!;
            WebUtility.HtmlDecode(_context.Render(title).Markup).ShouldBe("Íþróttafélagið Þór");
        });
    }

    [Fact]
    public void ShowsFullTitleAsOnlyHeadingOne_WithShortTitleBelow()
    {
        // Arrange
        ClubDetails team = new("thor", "Þór", "ÞÓR", "Íþróttafélagið Þór", "ISL", null, 2025, [], []);
        RegisterHttpClient(team);

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("h1").ShouldHaveSingleItem().TextContent.ShouldBe("Íþróttafélagið Þór");
            cut.Find(".club-hero-short").TextContent.ShouldBe("ÞÓR");
        });
    }

    [Fact]
    public void ShowsSelectedSeasonStandingsAndStrip_InTopCard()
    {
        // Arrange
        RegisterHttpClient(ClubWithSeasons(2024, 2019), seasonFor: year => SeasonWithResults(year, year - 2000));

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2019));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".club-standings-title").TextContent.ShouldBe("Liðakeppni 2019");
            cut.Find(".club-standings-place").TextContent.ShouldBe("1.");
            cut.Find(".stat-strip dt").TextContent.ShouldBe("Keppendur 2019");
            cut.Find(".stat-strip .stat-value").TextContent.ShouldBe("19");
        });
    }

    [Fact]
    public void TopCardFollowsSelectedYear_WithoutRequestingClubAgain()
    {
        // Arrange
        List<string> requestedPaths = RegisterHttpClient(ClubWithSeasons(2024, 2019), seasonFor: year => SeasonWithResults(year, year - 2000));
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2024));
        cut.WaitForAssertion(() => cut.Find(".club-standings-title").TextContent.ShouldBe("Liðakeppni 2024"));

        // Act
        cut.Render(p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2019));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".club-standings-title").TextContent.ShouldBe("Liðakeppni 2019");
            cut.Find(".stat-strip .stat-value").TextContent.ShouldBe("19");
            requestedPaths.ShouldBe(["/teams/thor", "/teams/thor/seasons/2024", "/teams/thor/seasons/2019"]);
        });
    }

    [Fact]
    public void TopCardDropsPreviousClubSeason_WhenClubChanges()
    {
        // Arrange
        RegisterHttpClient(ClubWithSeasons(2024), seasonFor: year => SeasonWithResults(year, 12), pendingSeasonSlug: "ka");
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2024));
        cut.WaitForAssertion(() => cut.Find(".club-standings-title").TextContent.ShouldBe("Liðakeppni 2024"));

        // Act
        cut.Render(p => p.Add(c => c.Slug, "ka").Add(c => c.Year, 2024));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-standings").Count.ShouldBe(0));
        cut.FindAll(".stat-strip").Count.ShouldBe(0);
    }

    [Fact]
    public void TopCardHasNoPanelOrStrip_WhenYearHasNoResults()
    {
        // Arrange
        RegisterHttpClient(ClubWithSeasons(2024));

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2021));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".club-season .empty-state").ShouldNotBeNull());
        cut.FindAll(".club-standings").Count.ShouldBe(0);
        cut.FindAll(".stat-strip").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsMemberRows_WhenTeamHasMembers()
    {
        // Arrange
        ClubDetails team = new(
            "thor",
            "Þór IF",
            "Þór",
            "Þór IF",
            "ISL",
            null,
            2025,
            [],
            [new ClubMember("jon-jonsson", "Jon Jonsson", 1990, 5, null, 2026, true)]);
        RegisterHttpClient(team);

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h2").TextContent.ShouldBe("Meðlimir (1)");
            cut.Find(".member-group--active h3").TextContent.ShouldBe("Virkir (1) kepptu 2025 eða 2026");
            IElement row = cut.Find(".member-group--active .member-row");
            row.QuerySelector(".member-name").ShouldNotBeNull().TextContent.ShouldBe("Jon Jonsson");
            row.QuerySelector(".member-born").ShouldNotBeNull().TextContent.ShouldBe("f. 1990");
            row.QuerySelector(".member-last-year").ShouldNotBeNull().TextContent.ShouldBe("2026");
            row.QuerySelector(".member-meets").ShouldNotBeNull().TextContent.ShouldBe("5 mót");
            row.QuerySelector("a").ShouldNotBeNull().GetAttribute("href").ShouldBe("/athletes/jon-jonsson");
        });
    }

    [Fact]
    public void ShowsEmptyMembersMessage_WhenTeamHasNoMembers()
    {
        // Arrange
        ClubDetails team = new("thor", "Þór IF", "Þór", "Þór IF", "ISL", null, 2025, [], []);
        RegisterHttpClient(team);

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".member-row").Count.ShouldBe(0);
            cut.Find(".empty-state").TextContent.ShouldContain("Engir meðlimir");
        });
    }

    [Fact]
    public void RendersLogoImg_WhenTeamHasLogo()
    {
        // Arrange
        ClubDetails team = new("thor", "Þór IF", "Þór", "Þór IF", "ISL", "thor.png", 2025, [], []);
        RegisterHttpClient(team);

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement img = cut.Find(".team-logo img");
            img.GetAttribute("src").ShouldStartWith($"{ClubLogoBaseUrl}/thor.png");
            img.GetAttribute("alt").ShouldBe("Þór IF");
            img.GetAttribute("loading").ShouldBe("lazy");
        });
    }

    [Fact]
    public void RendersShortNameShield_WhenTeamHasNoLogo()
    {
        // Arrange
        ClubDetails team = new("kr", "KR", "KR", "Kraftlyftingafélag Reykjavíkur", "ISL", null, 2025, [], []);
        RegisterHttpClient(team);

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "kr"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".team-logo--shield .team-logo-fallback-text").TextContent.ShouldBe("KR");
            cut.FindAll(".team-logo img").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void RendersMemberPhotoImg_WhenMemberHasProfileImage()
    {
        // Arrange
        ClubDetails team = new(
            "thor",
            "Þór IF",
            "Þór",
            "Þór IF",
            "ISL",
            null,
            2025,
            [],
            [new ClubMember("jon-jonsson", "Jon Jonsson", 1990, 5, "jon.jpg", 2026, true)]);
        RegisterHttpClient(team);

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement img = cut.Find(".member-row .athlete-photo img");
            img.GetAttribute("src").ShouldStartWith($"{ClubLogoBaseUrl}/jon.jpg");
        });
    }

    [Fact]
    public void RendersMemberPhotoPlaceholder_WhenMemberHasNoProfileImage()
    {
        // Arrange
        ClubDetails team = new(
            "thor",
            "Þór IF",
            "Þór",
            "Þór IF",
            "ISL",
            null,
            2025,
            [],
            [new ClubMember("jon-jonsson", "Jon Jonsson", 1990, 5, null, 2026, true)]);
        RegisterHttpClient(team);

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".member-row .athlete-photo svg").ShouldNotBeNull();
            cut.FindAll(".member-row .athlete-photo img").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void ShowsLatestSeason_WhenRouteHasNoYear()
    {
        // Arrange
        List<string> requestedPaths = RegisterHttpClient(ClubWithSeasons(2024, 2019));

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#club-season-heading").TextContent.ShouldBe("Tímabilið 2024");
            requestedPaths.ShouldContain("/teams/thor/seasons/2024");
        });
    }

    [Fact]
    public void ShowsRouteYearSeason_WhenRouteHasYear()
    {
        // Arrange
        List<string> requestedPaths = RegisterHttpClient(ClubWithSeasons(2024, 2019));

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2019));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#club-season-heading").TextContent.ShouldBe("Tímabilið 2019");
            requestedPaths.ShouldBe(["/teams/thor", "/teams/thor/seasons/2019"]);
        });
    }

    [Fact]
    public void ShowsNoResultsMessage_WhenClubDidNotCompeteInRouteYear()
    {
        // Arrange
        RegisterHttpClient(ClubWithSeasons(2024));

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2021));

        // Assert
        cut.WaitForAssertion(() =>
            cut.Find(".club-season .empty-state").TextContent.ShouldBe("Félagið keppti ekki árið 2021."));
    }

    [Fact]
    public void ReloadsOnlySeason_WhenYearChanges()
    {
        // Arrange
        List<string> requestedPaths = RegisterHttpClient(ClubWithSeasons(2024, 2019));
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2024));
        Eventually.Assert(() => requestedPaths.Count.ShouldBe(2));
        cut.WaitForAssertion(() => cut.Find(".season-timeline a[aria-label^='2019']"));
        string href = cut.Find(".season-timeline a[aria-label^='2019']").GetAttribute("href")!;

        // Act
        cut.Render(p => p.Add(c => c.Slug, "thor").Add(c => c.Year, int.Parse(href.Split('/')[^1], System.Globalization.CultureInfo.InvariantCulture)));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#club-season-heading").TextContent.ShouldBe("Tímabilið 2019");
            cut.Find(".season-timeline a[aria-current='page']").GetAttribute("href").ShouldBe("/teams/thor/2019");
            requestedPaths.ShouldBe(["/teams/thor", "/teams/thor/seasons/2024", "/teams/thor/seasons/2019"]);
        });
    }

    [Fact]
    public void ShowsTimelineAboveSectionNav_WhenClubHasTwoOrMoreSeasons()
    {
        // Arrange
        RegisterHttpClient(ClubWithSeasons(2024, 2022));

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement timeline = cut.Find("section[aria-label='Velja tímabil']");
            timeline.NextElementSibling.ShouldNotBeNull().ClassList.ShouldContain("section-nav");
            timeline.QuerySelectorAll(".season-timeline-label").Select(l => l.TextContent).ShouldBe(["2022", "2023", "2024"]);
            timeline.QuerySelector("a[aria-current='page']").ShouldNotBeNull().GetAttribute("aria-label").ShouldBe("2024, 12 keppendur");
        });
    }

    [Fact]
    public void HasNoTimeline_WhenClubHasOneSeason()
    {
        // Arrange
        RegisterHttpClient(ClubWithSeasons(2024));

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#club-season-heading").ShouldNotBeNull();
            cut.FindAll(".season-timeline").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void HasNoSeasonSection_WhenClubHasNoResults()
    {
        // Arrange
        List<string> requestedPaths = RegisterHttpClient(ClubWithSeasons());

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2024));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").ShouldNotBeNull();
            cut.FindAll(".club-season").Count.ShouldBe(0);
            cut.FindAll(".section-nav-link").Select(a => a.TextContent).ShouldBe(["Meðlimir (0)"]);
            requestedPaths.ShouldBe(["/teams/thor"]);
        });
    }

    [Fact]
    public void SectionNav_LinksSeasonAndMembers()
    {
        // Arrange
        RegisterHttpClient(ClubWithSeasons(2024));

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2024));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<IElement> links = cut.FindAll(".section-nav-link");
            links.Select(a => a.TextContent).ShouldBe(["Tímabil", "Meðlimir (0)"]);
            links.Select(a => a.GetAttribute("href")).ShouldBe(["/teams/thor/2024#timabil", "/teams/thor/2024#medlimir"]);
            cut.Find("#timabil").ShouldNotBeNull();
            cut.Find("#medlimir").ShouldNotBeNull();
        });
    }

    [Fact]
    public void ShowsRecordsBetweenSeasonAndMembers_WithMenuLinkAndStripCell()
    {
        // Arrange
        RegisterHttpClient(ClubWithSeasons(2024), seasonFor: year => SeasonWithResults(year, 12), records: RecordsOf(2, 1));

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2024));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("section > h2").Select(h => h.TextContent).ShouldBe(["Tímabilið 2024", "Gildandi Íslandsmet (3)", "Meðlimir (0)"]);
            IReadOnlyList<IElement> links = cut.FindAll(".section-nav-link");
            links.Select(a => a.TextContent).ShouldBe(["Tímabil", "Íslandsmet", "Meðlimir (0)"]);
            links[1].GetAttribute("href").ShouldBe("/teams/thor/2024#islandsmet");
            cut.FindAll(".stat-strip dt")[^1].TextContent.ShouldBe("Gildandi Íslandsmet");
            cut.FindAll(".stat-strip .stat-value")[^1].TextContent.ShouldBe("3");
        });
    }

    [Fact]
    public void ShowsRecords_WhenClubHasNoSeasonForRouteYear()
    {
        // Arrange
        RegisterHttpClient(ClubWithSeasons(2024), records: RecordsOf(1));

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2021));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#islandsmet h2").TextContent.ShouldBe("Gildandi Íslandsmet (1)");
            cut.FindAll(".section-nav-link").Select(a => a.TextContent).ShouldContain("Íslandsmet");
        });
    }

    [Fact]
    public void HasNoRecordsSectionLinkOrStripCell_WhenClubHoldsNoRecords()
    {
        // Arrange
        RegisterHttpClient(ClubWithSeasons(2024), seasonFor: year => SeasonWithResults(year, 12));

        // Act
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(
            p => p.Add(c => c.Slug, "thor").Add(c => c.Year, 2024));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".stat-strip").ShouldNotBeNull();
            cut.FindAll(".stat-strip dt").Select(d => d.TextContent).ShouldNotContain("Gildandi Íslandsmet");
            cut.FindAll("#islandsmet").Count.ShouldBe(0);
            cut.FindAll(".section-nav-link").Select(a => a.TextContent).ShouldBe(["Tímabil", "Meðlimir (0)"]);
        });
    }

    [Fact]
    public void ShowsResultsMessageInDeleteDialog_WhenClubHasParticipations()
    {
        // Arrange
        RegisterHttpClient(ClubWithSeasons(), onDelete: () => ConflictWithCode(ErrorCodes.TeamsHasParticipations));
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(p => p.Add(c => c.Slug, "thor"));
        cut.WaitForAssertion(() => cut.Find("#delete-club-dialog"));

        // Act
        cut.Find("#delete-club-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#delete-club-dialog .confirm-dialog-error").TextContent.ShouldBe("Ekki er hægt að eyða félagi sem á skráð úrslit."));
    }

    [Fact]
    public void ShowsAthletesMessageInDeleteDialog_WhenClubHasAthletes()
    {
        // Arrange
        RegisterHttpClient(ClubWithSeasons(), onDelete: () => ConflictWithCode("Teams.HasAthletes"));
        IRenderedComponent<ClubDetailsPage> cut = _context.Render<ClubDetailsPage>(p => p.Add(c => c.Slug, "thor"));
        cut.WaitForAssertion(() => cut.Find("#delete-club-dialog"));

        // Act
        cut.Find("#delete-club-dialog .btn-confirm").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#delete-club-dialog .confirm-dialog-error").TextContent.ShouldBe("Ekki er hægt að eyða félagi sem hefur íþróttafólk skráð."));
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static HttpResponseMessage ConflictWithCode(string code) =>
        new(HttpStatusCode.Conflict)
        {
            Content = JsonContent.Create(new ErrorResponse(code, "Conflict.")),
        };

    private static ClubRecords RecordsOf(params int[] recordCounts) =>
        new([.. recordCounts.Select(Holder)]);

    private static ClubRecordHolder Holder(int recordCount, int index) =>
        new(
            $"lifter-{index}",
            $"Lifter {index}",
            null,
            ["Hnébeygja"],
            [.. Enumerable.Range(0, recordCount).Select(_ => new ClubRecord("Hnébeygja", true, 200m, "83", "Opinn flokkur", new DateOnly(2024, 5, 1), "mot"))]);

    private static ClubDetails ClubWithSeasons(params int[] seasonYears) =>
        new("thor", "Þór IF", "Þór", "Þór IF", "ISL", null, 2025, [.. seasonYears.Select(y => new ClubSeasonYear(y, 12, false))], []);

    private static ClubSeason SeasonWithResults(int year, int athleteCount) =>
        new(
            year,
            athleteCount,
            1,
            1,
            0,
            0,
            [new ClubSeasonStanding(ClubSeasonStanding.Men, 1, 4, 24)],
            [],
            [],
            [new ClubSeasonMeet(1, "mot", "Mót", new DateOnly(year, 5, 1), true, 1, 0, 0, [])]);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNotFoundHttpClient() =>
        _context.Services.AddSingleton(new HttpClient(new NotFoundHttpMessageHandler()) { BaseAddress = new Uri("http://localhost") });

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private List<string> RegisterHttpClient(ClubDetails team, bool delay = false, Func<int, ClubSeason>? seasonFor = null, string? pendingSeasonSlug = null, ClubRecords? records = null, Func<HttpResponseMessage>? onDelete = null)
    {
        List<string> requestedPaths = [];
        ClubDetailsPageMockHandler handler = new(team, requestedPaths, seasonFor ?? (year => new ClubSeason(year, 0, 0, 0, 0, 0, [], [], [], [])), records ?? new ClubRecords([]), delay, pendingSeasonSlug, onDelete);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.JSInterop.SetupVoid("Kraftresults.scrollTimeline", _ => true);
        RegisterConfiguration();
        _context.AddAuthorization();
        return requestedPaths;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNullHttpClient()
    {
        NullClubHttpMessageHandler handler = new();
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

    private void RegisterConfiguration()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ImageBaseUrl"] = ClubLogoBaseUrl,
            })
            .Build();
        _context.Services.AddSingleton(configuration);
    }

    // Records about the club and its seasons in requestedPaths; the records request is served but not recorded.
    private sealed class ClubDetailsPageMockHandler(ClubDetails team, List<string> requestedPaths, Func<int, ClubSeason> seasonFor, ClubRecords records, bool delay = false, string? pendingSeasonSlug = null, Func<HttpResponseMessage>? onDelete = null) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            if (request.Method == HttpMethod.Delete && onDelete is not null)
            {
                return onDelete();
            }

            if (path.EndsWith("/records", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(records),
                };
            }

            requestedPaths.Add(path);

            const string seasonsSegment = "/seasons/";
            int seasonsIndex = path.IndexOf(seasonsSegment, StringComparison.Ordinal);

            if (seasonsIndex >= 0)
            {
                if (pendingSeasonSlug is not null && path.StartsWith($"/teams/{pendingSeasonSlug}/", StringComparison.Ordinal))
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }

                int year = int.Parse(path[(seasonsIndex + seasonsSegment.Length)..], System.Globalization.CultureInfo.InvariantCulture);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(seasonFor(year)),
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(team),
            };
        }
    }

    private sealed class NullClubHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }
}
