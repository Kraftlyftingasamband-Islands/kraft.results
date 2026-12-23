using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Web.Client.Features.Clubs;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Clubs;

// ManualTimeProvider starts on 1 January 2026, so the current year is 2026 and clubs are active from 2025.
public sealed class ClubsIndexTests : IDisposable
{
    private const string ClubLogoBaseUrl = "https://example.blob.core.windows.net/images";

    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsLoadingStateInitially()
    {
        // Arrange
        RegisterHttpClient([], delay: true);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki félög...");
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void ShowsActiveClubsAsCards_OrderedByActiveMembersMostFirst_ThenByTitle()
    {
        // Arrange
        RegisterHttpClient([
            Active("few", "Ýmir", activeMembers: 3),
            Active("none", "Akranes", activeMembers: 0),
            Active("many", "Breiðablik", activeMembers: 10),
            Active("few-b", "Ármann", activeMembers: 3),
            Inactive("old", "Grótta"),
        ]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-card").Select(c => c.GetAttribute("href"))
            .ShouldBe(["/teams/many", "/teams/few-b", "/teams/few", "/teams/none"]));
    }

    [Fact]
    public void Card_ShowsNameAndActiveMemberCount()
    {
        // Arrange
        RegisterHttpClient([Active("thor", "Þór", activeMembers: 21)]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement card = cut.Find(".club-card");
            card.QuerySelector(".club-card-name")!.TextContent.ShouldBe("Þór");
            card.QuerySelector(".club-card-count")!.TextContent.ShouldBe("21");
            card.QuerySelector(".club-card-count-label")!.TextContent.ShouldBe("virkur");
        });
    }

    [Fact]
    public void Card_ShowsZeroActiveMembers_WhenActiveClubHasNone()
    {
        // Arrange
        RegisterHttpClient([Active("thor", "Þór", activeMembers: 0)]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".club-card-count").TextContent.ShouldBe("0");
            cut.Find(".club-card-count-label").TextContent.ShouldBe("virkir");
        });
    }

    [Fact]
    public void Card_ShowsWinningSeasonCount_WhenClubHasWon()
    {
        // Arrange
        RegisterHttpClient([
            Active("thor", "Þór", activeMembers: 5, Year(2019, 4, won: true), Year(2021, 6, won: true), Year(2025, 3)),
        ]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".club-card-history").TextContent.ShouldBe("2 sigurár í liðakeppni"));
    }

    [Fact]
    public void Card_ShowsFirstYear_WhenClubHasNeverWon()
    {
        // Arrange
        RegisterHttpClient([Active("thor", "Þór", activeMembers: 5, Year(2019, 4), Year(2025, 3))]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".club-card-history").TextContent.ShouldBe("Frá 2019"));
    }

    [Fact]
    public void Cards_ShareOneYearAxis_FromEarliestActiveYearToCurrentYear()
    {
        // Arrange
        RegisterHttpClient([
            Active("late", "Seinn", activeMembers: 2, Year(2023, 2), Year(2025, 3)),
            Active("early", "Snemma", activeMembers: 1, Year(2020, 1), Year(2025, 1)),
            Inactive("older", "Eldri", Year(2001, 4)),
        ]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<IElement> cards = cut.FindAll(".club-card");
            cards.Count.ShouldBe(2);
            cards.Select(card => card.QuerySelectorAll(".club-card-year").Length).ShouldBe([7, 7]);
            cards.Select(card => card.QuerySelector(".club-card-axis-start")?.TextContent).ShouldBe(["2020", "2020"]);
            cards.Select(card => card.QuerySelector(".club-card-axis-end")?.TextContent).ShouldBe(["2026", "2026"]);
        });
    }

    [Fact]
    public void Card_BarsCarryEachYearsAthleteCount_AndLeaveYearsWithoutResultsEmpty()
    {
        // Arrange
        RegisterHttpClient([Active("thor", "Þór", activeMembers: 5, Year(2023, 21), Year(2025, 4))]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<IElement> years = cut.FindAll(".club-card-year");
            years.Select(y => y.GetAttribute("title")).ShouldBe([
                "2023: 21 keppandi",
                "2024: 0 keppendur",
                "2025: 4 keppendur",
                "2026: 0 keppendur",
            ]);
            years.Select(y => y.QuerySelector(".club-card-bar") is not null).ShouldBe([true, false, true, false]);
        });
    }

    [Fact]
    public void Card_ScalesBarsToTheClubsOwnMaximum_WithAMinimumHeight()
    {
        // Arrange
        RegisterHttpClient([Active("thor", "Þór", activeMembers: 5, Year(2024, 100), Year(2025, 1))]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-card-bar").Select(b => b.GetAttribute("style"))
            .ShouldBe(["height: 32px", "height: 2px"]));
    }

    [Fact]
    public void Card_MarksWinningYearsInGold()
    {
        // Arrange
        RegisterHttpClient([Active("thor", "Þór", activeMembers: 5, Year(2024, 3, won: true), Year(2025, 4))]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-card-year")
            .Select(y => y.QuerySelector(".club-win-mark") is not null)
            .ShouldBe([true, false, false]));
    }

    [Fact]
    public void ShowsOtherClubsUnderTheirOwnHeading_OrderedByTitle()
    {
        // Arrange
        RegisterHttpClient([
            Inactive("b", "Breiðablik", Year(2010, 1)),
            Inactive("aa", "Ármann", Year(2010, 1)),
            Inactive("a", "Akureyri", Year(2010, 1)),
            Active("now", "Nýtt", activeMembers: 1),
        ]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#other-clubs-heading").TextContent.ShouldBe("Önnur félög");
            cut.FindAll(".other-club").Select(r => r.GetAttribute("href"))
                .ShouldBe(["/teams/a", "/teams/aa", "/teams/b"]);
        });
    }

    [Theory]
    [InlineData(new[] { 2008, 2012, 2016 }, "2008–2016")]
    [InlineData(new[] { 2012 }, "2012")]
    [InlineData(new int[0], "")]
    public void OtherClub_ShowsFirstAndLastYearWithResults(int[] years, string expected)
    {
        // Arrange
        RegisterHttpClient([Inactive("grotta", "Grótta", years.Select(y => Year(y, 1)).ToArray())]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".other-club-years").TextContent.ShouldBe(expected));
    }

    [Fact]
    public void OtherClub_ShowsWinningSeasonCountWithGoldMark_WhenClubHasWon()
    {
        // Arrange
        RegisterHttpClient([
            Inactive("grotta", "Grótta", Year(2012, 19, won: true), Year(2013, 27, won: true), Year(2016, 32)),
        ]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement wins = cut.Find(".other-club-wins");
            wins.TextContent.Trim().ShouldBe("2");
            wins.QuerySelector(".club-win-mark").ShouldNotBeNull();
        });
    }

    [Fact]
    public void OtherClub_ShowsNoWins_WhenClubHasNeverWon()
    {
        // Arrange
        RegisterHttpClient([Inactive("grotta", "Grótta", Year(2012, 19))]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".other-club-name").TextContent.ShouldBe("Grótta");
            cut.FindAll(".other-club-wins").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ShowsHowManyClubsAreActive_AndSinceWhichYear()
    {
        // Arrange
        RegisterHttpClient([Active("a", "A", 1), Active("b", "B", 1), Inactive("c", "C")]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".active-clubs-caption").TextContent
            .ShouldStartWith("2 félög áttu keppanda 2025 eða 2026."));
    }

    [Fact]
    public void ShowsCreateClubAction_ForAdmins()
    {
        // Arrange
        BunitAuthorizationContext authorization = RegisterHttpClient([Active("thor", "Þór", 1)]);
        authorization.SetAuthorized("admin");
        authorization.SetRoles("Admin");

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        IElement action = cut.Find(".page-header a.btn-action");
        (action.GetAttribute("href"), action.TextContent.Trim()).ShouldBe(("/teams/create", "Stofna félag"));
    }

    [Fact]
    public void RendersLogoImg_WhenClubHasLogoImageFilename()
    {
        // Arrange
        RegisterHttpClient([Active("thor", "Þór", 12) with { LogoImageFilename = "thor.png" }]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement img = cut.Find(".club-card .team-logo img");
            img.GetAttribute("src").ShouldBe($"{ClubLogoBaseUrl}/thor.png?width=64&height=64&crop=auto");
            img.GetAttribute("alt").ShouldBe(string.Empty);
        });
    }

    [Fact]
    public void RendersShortNameShield_WhenClubHasNoLogoImageFilename()
    {
        // Arrange
        RegisterHttpClient([Active("kr", "Kraftlyftingafélag Reykjavíkur", 5), Inactive("lfa", "LyftAust")]);

        // Act
        IRenderedComponent<ClubsIndex> cut = _context.Render<ClubsIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".club-card .team-logo--shield .team-logo-fallback-text").TextContent.ShouldBe("KR");
            cut.Find(".other-club .team-logo--shield .team-logo-fallback-text").TextContent.ShouldBe("LYF");
            cut.FindAll(".team-logo img").Count.ShouldBe(0);
        });
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static ClubSeasonYear Year(int year, int athleteCount, bool won = false) =>
        new(year, athleteCount, won);

    private static ClubSummary Active(string slug, string title, int activeMembers, params ClubSeasonYear[] years) =>
        Club(slug, title, isActive: true, activeMembers, years.Length > 0 ? years : [Year(2025, 1)]);

    private static ClubSummary Inactive(string slug, string title, params ClubSeasonYear[] years) =>
        Club(slug, title, isActive: false, 0, years);

    private static ClubSummary Club(string slug, string title, bool isActive, int activeMembers, ClubSeasonYear[] years) =>
        new(
            slug,
            title,
            title == "Kraftlyftingafélag Reykjavíkur" ? "KR" : title[..Math.Min(3, title.Length)].ToUpperInvariant(),
            null,
            isActive,
            activeMembers,
            years.Count(y => y.IsTeamCompetitionWinner),
            years);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private BunitAuthorizationContext RegisterHttpClient(List<ClubSummary> clubs, bool delay = false)
    {
        MockHttpMessageHandler<ClubSummary> handler = new(clubs, delay);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        return RegisterServices();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        RegisterServices();
    }

    private BunitAuthorizationContext RegisterServices()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ImageBaseUrl"] = ClubLogoBaseUrl,
            })
            .Build();
        _context.Services.AddSingleton(configuration);
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        return _context.AddAuthorization();
    }
}
