using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts.Dashboard;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Dashboard;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Dashboard;

public sealed class DashboardPageTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void WhenRegistrationIsOpen_RendersActiveRowWithLinkAndStatus()
    {
        DashboardSummary summary = MakeSummary(upcomingMeets: [MakeMeet("next", "Næsta mót", upcoming: true, participants: 0, registrationOpen: true)]);

        IRenderedComponent<DashboardPage> cut = Render(summary);

        cut.WaitForAssertion(() =>
        {
            cut.Find("article.meet-card--active a[href='/meets/next']").TextContent.ShouldBe("Næsta mót");
            cut.Markup.ShouldContain("Skráning opin");
        });
    }

    [Fact]
    public void WhenUpcomingMeetListsRegistrations_RendersPlainRowWithRegistrationCount()
    {
        DashboardSummary summary = MakeSummary(upcomingMeets: [MakeMeet("next", "Næsta mót", upcoming: true, participants: 7, showsRegistrations: true)]);

        IRenderedComponent<DashboardPage> cut = Render(summary);

        cut.WaitForAssertion(() =>
        {
            cut.FindAll("article.meet-card--active").Count.ShouldBe(0);
            cut.Markup.ShouldNotContain("Skráning opin");
            cut.Markup.ShouldContain("skráðir");
        });
    }

    [Fact]
    public void WhenUpcomingMeetHasNoParticipants_RendersLinkedGhostRowWithoutCount()
    {
        DashboardSummary summary = MakeSummary(upcomingMeets: [MakeMeet("ghost", "Draugamót", upcoming: true, participants: 0)]);

        IRenderedComponent<DashboardPage> cut = Render(summary);

        cut.WaitForAssertion(() =>
        {
            cut.FindAll("article.meet-card--ghost").Count.ShouldBe(1);
            cut.FindAll("article.meet-card--ghost a[href='/meets/ghost']").Count.ShouldBe(1);
            cut.FindAll("article.meet-card--ghost .esc-stat").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void WhenUpcomingMeetsIsEmpty_RendersUpcomingEmptyState()
    {
        IRenderedComponent<DashboardPage> cut = Render(MakeSummary());

        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Engin mót skráð í dagatal"));
    }

    [Fact]
    public void WhenPreviousMeetsPresent_RendersPastDateTileAndNoCount()
    {
        DashboardSummary summary = MakeSummary(previousMeets: [MakeMeet("old", "Gamalt mót", upcoming: false, participants: 5)]);

        IRenderedComponent<DashboardPage> cut = Render(summary);

        cut.WaitForAssertion(() =>
        {
            cut.Markup.ShouldContain("Fyrri mót");
            AngleSharp.Dom.IElement tile = cut.Find("article.meet-card time");
            tile.TextContent.ShouldContain("15");
            tile.TextContent.ShouldContain("mar.");
            cut.FindAll("article.meet-card .esc-stat").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void WhenUpcomingMeet_DateTileShowsDayAndMonth()
    {
        DashboardSummary summary = MakeSummary(upcomingMeets: [MakeMeet("next", "Næsta mót", upcoming: true, participants: 1, date: new DateOnly(2027, 1, 23))]);

        IRenderedComponent<DashboardPage> cut = Render(summary);

        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement tile = cut.Find("article.meet-card time");
            tile.TextContent.ShouldContain("23");
            tile.TextContent.ShouldContain("jan.");
        });
    }

    [Fact]
    public void WhenNoPreviousMeets_OmitsPreviousMeetsCard()
    {
        IRenderedComponent<DashboardPage> cut = Render(MakeSummary());

        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Næstu mót"));
        cut.Markup.ShouldNotContain("Fyrri mót");
    }

    [Fact]
    public void WhenSpotlightIsNull_RendersWithoutSpotlight()
    {
        IRenderedComponent<DashboardPage> cut = Render(MakeSummary());

        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Næstu mót"));
        cut.Markup.ShouldNotContain("Síðasta mót");
    }

    [Fact]
    public void WhenRendered_SeasonHeadingUsesSeasonYear()
    {
        IRenderedComponent<DashboardPage> cut = Render(MakeSummary(seasonYear: 2025));

        cut.WaitForAssertion(() => cut.Find("h2.season-title").TextContent.ShouldBe("Tímabilið 2025"));
    }

    [Fact]
    public void WhenNoTeamStandings_OmitsTeamCompetitionCardAndSpansRankings()
    {
        IRenderedComponent<DashboardPage> cut = Render(MakeSummary());

        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Stigatafla, klassík"));
        cut.FindAll("h3").Count(h => h.TextContent == "Liðakeppni").ShouldBe(0);
        cut.Find(".season-grid > article.span-all h3").TextContent.ShouldBe("Stigatafla, klassík");
    }

    [Fact]
    public void WhenTeamStandingsPresent_RankingsCardDoesNotSpanGrid()
    {
        DashboardSummary summary = MakeSummary(
            teamsMen: [new TeamCompetitionStanding(1, "Ármann", "ÁRM", "armann", null, 100)]);

        IRenderedComponent<DashboardPage> cut = Render(summary);

        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Stigatafla, klassík"));
        cut.FindAll(".span-all").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenSpotlightPresent_RendersTwoColumnBandWithSpotlightBeforeCalendar()
    {
        DashboardSpotlight spotlight = new(
            MakeMeet("evropumot", "Evrópumót"),
            BestLifterMen: null,
            BestLifterWomen: null,
            RecordHolderCount: 0,
            RecordHolders: []);

        IRenderedComponent<DashboardPage> cut = Render(MakeSummary(spotlight: spotlight));

        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Síðasta mót"));
        AngleSharp.Dom.IElement band = cut.Find(".band");
        band.ClassList.ShouldNotContain("band--single");
        band.Children.Length.ShouldBe(2);
        band.Children[0].QuerySelector("h2")!.TextContent.ShouldBe("Evrópumót");
        band.Children[1].ClassList.ShouldContain("calendar");
    }

    [Fact]
    public void WhenSpotlightIsNull_BandIsSingleColumn()
    {
        IRenderedComponent<DashboardPage> cut = Render(MakeSummary());

        cut.WaitForAssertion(() => cut.Find(".band").ClassList.ShouldContain("band--single"));
        cut.Find(".band").Children.Length.ShouldBe(1);
    }

    [Fact]
    public void WhenTeamStandingsPresent_RendersTeamCompetitionCard()
    {
        DashboardSummary summary = MakeSummary(
            teamsMen: [new TeamCompetitionStanding(1, "Ármann", "ÁRM", "armann", null, 100)]);

        IRenderedComponent<DashboardPage> cut = Render(summary);

        cut.WaitForAssertion(() => cut.FindAll("h3").Count(h => h.TextContent == "Liðakeppni").ShouldBe(1));
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    [Fact]
    public void ShowsTheMeetsInProgressAboveTheWaitingRequests_ForAnAdmin()
    {
        // Arrange
        MeetInProgress meet = new("byrjendamot", "Byrjendamót", new DateOnly(2027, 1, 23), null, false, MeetProgress.Ongoing, [1], true);
        WaitingRequestCounts counts = new(null, new WaitingRequestCount(2, null), string.Empty, []);
        RegisterHttpClient(MakeSummary(), [meet], counts);
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");

        // Act
        IRenderedComponent<DashboardPage> cut = _context.Render<DashboardPage>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".meets-in-progress").Count.ShouldBe(1);
            cut.FindAll(".waiting-notice").Count.ShouldBe(1);
        });
        string markup = cut.Markup;
        markup.IndexOf("Mót í vinnslu", StringComparison.Ordinal).ShouldBeLessThan(markup.IndexOf("waiting-notice", StringComparison.Ordinal));
    }

    private static MeetSummary MakeMeet(
        string slug,
        string title,
        bool upcoming = false,
        int participants = 5,
        DateOnly? date = null,
        bool registrationOpen = false,
        bool showsRegistrations = false) =>
        new(
            Slug: slug,
            Title: title,
            Location: "Reykjavík",
            StartDate: date ?? new DateOnly(2024, 3, 15),
            EndDate: null,
            Category: "Kraftlyftingar",
            TypeShortName: "Kraftlyftingar",
            IsClassic: true,
            IsInternational: false,
            IsUpcoming: upcoming,
            IsOngoing: false,
            ParticipantCount: participants,
            AgeGroups: MeetAgeGroups.None,
            IsRegistrationOpen: registrationOpen,
            ShowsRegistrations: showsRegistrations);

    private static DashboardSummary MakeSummary(
        IReadOnlyList<MeetSummary>? upcomingMeets = null,
        IReadOnlyList<MeetSummary>? previousMeets = null,
        int seasonYear = 2024,
        IReadOnlyList<TeamCompetitionStanding>? teamsMen = null,
        DashboardSpotlight? spotlight = null) =>
        new(
            SeasonStats: new DashboardSeasonStats(Meets: 0, Athletes: 0, Records: 0, Clubs: 0),
            UpcomingMeets: upcomingMeets ?? [],
            TopRankingsMen: [],
            TopRankingsWomen: [],
            TeamStandingsMen: teamsMen ?? [],
            TeamStandingsWomen: [],
            SeasonYear: seasonYear,
            Spotlight: spotlight,
            PreviousMeets: previousMeets ?? []);

    private IRenderedComponent<DashboardPage> Render(DashboardSummary summary)
    {
        RegisterHttpClient(summary);
        return _context.Render<DashboardPage>();
    }

    private void RegisterHttpClient(DashboardSummary summary)
    {
        RegisterHttpClient(summary, [], null);
        _context.AddAuthorization();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(DashboardSummary summary, IReadOnlyList<MeetInProgress> inProgress, WaitingRequestCounts? counts)
    {
        DashboardPageMockHandler handler = new(summary) { InProgress = inProgress, Counts = counts };
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<WaitingRequestsState>();
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
    }

    private sealed class DashboardPageMockHandler(DashboardSummary summary) : HttpMessageHandler
    {
        internal IReadOnlyList<MeetInProgress> InProgress { get; init; } = [];

        internal WaitingRequestCounts? Counts { get; init; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            HttpContent content = request.RequestUri!.AbsolutePath switch
            {
                "/meets/in-progress" => JsonContent.Create(InProgress),
                "/users/me" => JsonContent.Create(new CurrentUser(null, null, null)),
                "/users/me/waiting-requests" => JsonContent.Create(Counts),
                _ => JsonContent.Create(summary),
            };

            HttpResponseMessage response = new(HttpStatusCode.OK)
            {
                Content = content,
            };
            return Task.FromResult(response);
        }
    }
}
