using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts.Dashboard;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.Web.Client.Features.Dashboard;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Dashboard;

public sealed class DashboardPageTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void WhenUpcomingMeetHasParticipants_RendersActiveRowWithLinkStatusAndCount()
    {
        DashboardSummary summary = MakeSummary(upcomingMeets: [MakeMeet("next", "Næsta mót", upcoming: true, participants: 7)]);

        IRenderedComponent<DashboardPage> cut = Render(summary);

        cut.WaitForAssertion(() =>
        {
            cut.Find("article.meet-card--active a[href='/meets/next']").TextContent.ShouldBe("Næsta mót");
            cut.Markup.ShouldContain("Skráning opin");
            cut.Markup.ShouldContain("skráðir");
        });
    }

    [Fact]
    public void WhenUpcomingMeetHasNoParticipants_RendersGhostRowWithoutLinkOrCount()
    {
        DashboardSummary summary = MakeSummary(upcomingMeets: [MakeMeet("ghost", "Draugamót", upcoming: true, participants: 0)]);

        IRenderedComponent<DashboardPage> cut = Render(summary);

        cut.WaitForAssertion(() =>
        {
            cut.FindAll("article.meet-card--ghost").Count.ShouldBe(1);
            cut.FindAll("article.meet-card--ghost a").Count.ShouldBe(0);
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
        cut.FindAll(".span-all").Count.ShouldBe(1);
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

    private static MeetSummary MakeMeet(string slug, string title, bool upcoming = false, int participants = 5, DateOnly? date = null) =>
        new(
            Slug: slug,
            Title: title,
            Location: "Reykjavík",
            StartDate: date ?? new DateOnly(2024, 3, 15),
            Category: "Kraftlyftingar",
            IsClassic: true,
            IsUpcoming: upcoming,
            ParticipantCount: participants);

    private static DashboardSummary MakeSummary(
        IReadOnlyList<MeetSummary>? upcomingMeets = null,
        IReadOnlyList<MeetSummary>? previousMeets = null,
        int seasonYear = 2024,
        IReadOnlyList<TeamCompetitionStanding>? teamsMen = null) =>
        new(
            SeasonStats: new DashboardSeasonStats(Meets: 0, Athletes: 0, Records: 0, Clubs: 0),
            RecentMeets: [],
            UpcomingMeets: upcomingMeets ?? [],
            TopRankingsMen: [],
            TopRankingsWomen: [],
            LatestRecordsMen: [],
            LatestRecordsWomen: [],
            TeamStandingsMen: teamsMen ?? [],
            TeamStandingsWomen: [],
            SeasonYear: seasonYear,
            Spotlight: null,
            PreviousMeets: previousMeets ?? []);

    private IRenderedComponent<DashboardPage> Render(DashboardSummary summary)
    {
        RegisterHttpClient(summary);
        return _context.Render<DashboardPage>();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(DashboardSummary summary)
    {
        DashboardPageMockHandler handler = new(summary);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _context.AddAuthorization();
    }

    private sealed class DashboardPageMockHandler(DashboardSummary summary) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            HttpResponseMessage response = new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(summary),
            };
            return Task.FromResult(response);
        }
    }
}
